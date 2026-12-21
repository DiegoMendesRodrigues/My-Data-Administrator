using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>
/// Oracle has no read-only session, only a read-only transaction. A read-only session therefore runs each command (outside
/// the user's own transaction) in a transaction that starts with <c>SET TRANSACTION READ ONLY</c> and is always rolled back:
/// a write fails with ORA-01456. DDL commits by itself and leaves that transaction, so the statement classifier remains the
/// guard for it (ADR-MDA-032). Prevents accidents only; the final authority is the user's privileges.
/// </summary>
internal sealed class OracleQueryExecutor(OracleProvider provider) : AdoNetQueryExecutor(provider)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1.2);

    protected override async Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.ReadOnly || transaction is not null)
        {
            return await base.ExecuteCoreAsync(session, connection, transaction, command, cancellationToken).ConfigureAwait(false);
        }

        Result<QueryExecutionResult> result = default!;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await using var guard = await BeginReadOnlyAsync(connection, cancellationToken).ConfigureAwait(false);
            try
            {
                result = await base.ExecuteCoreAsync(session, connection, guard, command, cancellationToken).ConfigureAwait(false);
            }
            catch (DbException ex) when (attempt < MaxAttempts && ex.Message.Contains("ORA-01466", StringComparison.Ordinal))
            {
                // Thrown by the reader before any row was buffered: run it again.
                result = default!;
                await RollbackAsync(guard).ConfigureAwait(false);
                await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
                continue;
            }
            finally
            {
                await RollbackAsync(guard).ConfigureAwait(false);
            }

            if (!IsTableChanged(result.Error) || attempt == MaxAttempts)
            {
                break;
            }

            await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    protected override async Task<Result<StreamSummary>> StreamCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        IRowSink sink,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.ReadOnly || transaction is not null)
        {
            return await base.StreamCoreAsync(session, connection, transaction, command, sink, cancellationToken).ConfigureAwait(false);
        }

        Result<StreamSummary> result = default!;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await using var guard = await BeginReadOnlyAsync(connection, cancellationToken).ConfigureAwait(false);
            try
            {
                result = await base.StreamCoreAsync(session, connection, guard, command, sink, cancellationToken).ConfigureAwait(false);
            }
            catch (DbException ex) when (attempt < MaxAttempts && ex.Message.Contains("ORA-01466", StringComparison.Ordinal))
            {
                // Thrown by the reader before the first row, so nothing reached the sink yet: run it again.
                result = default!;
                await RollbackAsync(guard).ConfigureAwait(false);
                await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
                continue;
            }
            finally
            {
                await RollbackAsync(guard).ConfigureAwait(false);
            }

            if (!IsTableChanged(result.Error) || attempt == MaxAttempts)
            {
                break;
            }

            await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    // ORA-01466: a read-only transaction that starts right after a DDL on the table cannot read it; a second later it can.
    private static bool IsTableChanged(Error? error) =>
        error is { } e && (e.Code.EndsWith("ORA-01466", StringComparison.Ordinal) || e.Message.Contains("ORA-01466", StringComparison.Ordinal));

    private static async Task<DbTransaction> BeginReadOnlyAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var guard = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = guard;
        command.CommandText = "SET TRANSACTION READ ONLY";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return guard;
    }

    private static async Task RollbackAsync(DbTransaction guard)
    {
        try
        {
            await guard.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            // The transaction already ended (a statement that committed, or a broken connection).
        }
    }
}
