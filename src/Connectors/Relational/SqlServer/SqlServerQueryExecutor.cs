using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>
/// SQL Server has no read-only session mode, so read-only sessions run each command inside a
/// transaction (or a savepoint of the user's transaction) and roll it back when the command changed
/// data: rows affected, or read/write transaction log records in the session's database when the
/// login can read sys.dm_tran_database_transactions (ADR-MDA-011). tempdb is left out: worktables
/// of plain reads write log records there. Prevents accidents only; the final authority is
/// the login's permissions.
/// </summary>
internal sealed class SqlServerQueryExecutor(SqlServerProvider provider) : AdoNetQueryExecutor(provider)
{
    private const string Savepoint = "mda_read_only_guard";

    private const string LogRecordsSql = """
        SELECT CAST(ISNULL(SUM(dt.database_transaction_log_record_count), 0) AS bigint)
        FROM sys.dm_tran_database_transactions dt
        JOIN sys.dm_tran_session_transactions st ON st.transaction_id = dt.transaction_id
        WHERE st.session_id = @@SPID AND dt.database_id = DB_ID() AND dt.database_transaction_type = 1
        """;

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
        var guard = transaction ?? await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
        var ownsGuard = transaction is null;
        var finished = false;
        try
        {
            if (!ownsGuard)
            {
                await guard.SaveAsync(Savepoint, cancellationToken).ConfigureAwait(false);
            }

            var before = await LogRecordsAsync(connection, guard, cancellationToken).ConfigureAwait(false);
            Result<QueryExecutionResult> result;
            await using (var dbCommand = CreateCommand(connection, guard, command))
            {
                result = await ReadResultsAsync(dbCommand, stopEarly: true, cancellationToken).ConfigureAwait(false);
            }

            if (await TransactionCountAsync(connection, guard, cancellationToken).ConfigureAwait(false) == 0)
            {
                finished = true;
                return SqlProvider.TransactionControlInReadOnly;
            }

            var after = await LogRecordsAsync(connection, guard, cancellationToken).ConfigureAwait(false);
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

    private static async Task<long?> LogRecordsAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = LogRecordsSql;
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
