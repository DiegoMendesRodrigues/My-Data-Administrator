using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Db2 has no read-only session. A read-only session runs each command (outside the user's own transaction) in a transaction
/// that is always rolled back; Db2 DDL is transactional, so nothing persists. The statement classifier remains the first guard
/// and the privileges of the user the final one (ADR-MDA-040). Prevents accidents only.
/// </summary>
internal sealed class Db2QueryExecutor(Db2Provider provider) : AdoNetQueryExecutor(provider)
{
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

        await using var guard = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await base.ExecuteCoreAsync(session, connection, guard, command, cancellationToken).ConfigureAwait(false);

            // The rollback undoes the change: say so, instead of reporting rows affected that never persisted.
            return result.IsSuccess && result.Value.RowsAffected > 0 ? provider.ReadOnlyViolation : result;
        }
        finally
        {
            await RollbackAsync(guard).ConfigureAwait(false);
        }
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

        await using var guard = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await base.StreamCoreAsync(session, connection, guard, command, sink, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await RollbackAsync(guard).ConfigureAwait(false);
        }
    }

    private static async Task RollbackAsync(DbTransaction guard)
    {
        try
        {
            await guard.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            // The transaction already ended (a broken connection).
        }
    }
}
