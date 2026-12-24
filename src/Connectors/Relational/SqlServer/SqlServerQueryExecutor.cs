using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>
/// SQL Server has no read-only session mode, so read-only sessions run each command inside a
/// transaction (or a savepoint of the user's transaction) and roll it back when the command changed
/// data: rows affected, or new write locks (X, IX, SIX, Sch-M, BU) held by the transaction outside
/// tempdb, when the login can read sys.dm_tran_locks (ADR-MDA-011). A read under READ COMMITTED
/// never keeps such locks, whatever background work (statistics, ghost cleanup) the engine logs
/// meanwhile. Prevents accidents only; the final authority is the login's permissions.
/// </summary>
internal sealed class SqlServerQueryExecutor(SqlServerProvider provider) : AdoNetQueryExecutor(provider)
{
    private const string Savepoint = "mda_read_only_guard";

    private const string WriteLocksSql = """
        SELECT CAST(COUNT(*) AS bigint) FROM sys.dm_tran_locks
        WHERE request_session_id = @@SPID AND request_owner_type = 'TRANSACTION' AND resource_database_id <> 2
          AND request_mode IN ('X', 'IX', 'SIX', 'Sch-M', 'BU')
        """;

    // The connections that are in plan mode: the server only compiles what they receive, until the mode is turned off.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DbConnection, object> _planning = [];

    private SqlServerProvider SqlProvider => (SqlServerProvider)Provider;

    protected override async Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.ReadOnly)
        {
            return await base.ExecuteCoreAsync(session, connection, transaction, command, cancellationToken).ConfigureAwait(false);
        }

        ArgumentNullException.ThrowIfNull(connection);

        // In plan mode the checks below would be planned instead of run, and nothing the server receives is executed.
        var turnsOn = command.Text is "SET SHOWPLAN_TEXT ON" or "SET SHOWPLAN_XML ON";
        if (turnsOn || _planning.TryGetValue(connection, out _))
        {
            var planned = await base.ExecuteCoreAsync(session, connection, transaction, command, cancellationToken).ConfigureAwait(false);
            if (turnsOn && planned.IsSuccess)
            {
                _planning.AddOrUpdate(connection, connection);
            }
            else if (command.Text is "SET SHOWPLAN_TEXT OFF" or "SET SHOWPLAN_XML OFF" && planned.IsSuccess)
            {
                _planning.Remove(connection);
            }

            return planned;
        }

        var guard = transaction ?? await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        var ownsGuard = transaction is null;
        var finished = false;
        try
        {
            if (!ownsGuard)
            {
                await guard.SaveAsync(Savepoint, cancellationToken).ConfigureAwait(false);
            }

            var before = await WriteLocksAsync(connection, guard, cancellationToken).ConfigureAwait(false);
            Result<QueryExecutionResult> result;
            await using (var dbCommand = CreateCommand(connection, guard, command))
            {
                result = await ReadResultsAsync(dbCommand, stopEarly: !command.ReadAllResultSets, cancellationToken).ConfigureAwait(false);
            }

            if (await TransactionCountAsync(connection, guard, cancellationToken).ConfigureAwait(false) == 0)
            {
                finished = true;
                return SqlProvider.TransactionControlInReadOnly;
            }

            var after = await WriteLocksAsync(connection, guard, cancellationToken).ConfigureAwait(false);
            var changed = result.Value.RowsAffected > 0 || (before is not null && after > before);
            if (changed)
            {
                await UndoAsync(guard, ownsGuard).ConfigureAwait(false);
                finished = true;
                return SqlProvider.ReadOnlyViolation;
            }

            return result;
        }
        finally
        {
            if (!finished)
            {
                await UndoAsync(guard, ownsGuard).ConfigureAwait(false);
            }

            if (ownsGuard)
            {
                await guard.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// A streamed read of a read-only session runs inside a transaction that is always rolled back (or a savepoint of the
    /// user's transaction): the command is a generated SELECT that the classifier already accepted, so the lock check of
    /// <see cref="ExecuteCoreAsync"/> is not repeated for it.
    /// </summary>
    protected override async Task<Result<StreamSummary>> StreamCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.ReadOnly)
        {
            return await base.StreamCoreAsync(session, connection, transaction, command, sink, cancellationToken).ConfigureAwait(false);
        }

        ArgumentNullException.ThrowIfNull(connection);
        var guard = transaction ?? await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        var ownsGuard = transaction is null;
        try
        {
            if (!ownsGuard)
            {
                await guard.SaveAsync(Savepoint, cancellationToken).ConfigureAwait(false);
            }

            await using var dbCommand = CreateCommand(connection, guard, command);
            return await StreamReaderAsync(dbCommand, sink, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await UndoAsync(guard, ownsGuard).ConfigureAwait(false);
            if (ownsGuard)
            {
                await guard.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Rolls back the guard transaction, or to the savepoint inside the user's transaction.</summary>
    private static async Task UndoAsync(DbTransaction guard, bool ownsGuard)
    {
        try
        {
            if (ownsGuard)
            {
                await guard.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                await guard.RollbackAsync(Savepoint, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            // The transaction already ended (a batch that committed or rolled back, or a broken connection).
        }
    }

    private static async Task<long?> WriteLocksAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = WriteLocksSql;
            return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        }
        catch (DbException)
        {
            // No VIEW SERVER STATE permission: rows affected is the only signal.
            return null;
        }
    }

    private static async Task<int> TransactionCountAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT @@TRANCOUNT";
            return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        }
        catch (InvalidOperationException)
        {
            // SqlClient refuses to use a transaction the batch already completed.
            return 0;
        }
    }
}
