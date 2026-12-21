using System.Data.Common;
using FirebirdSql.Data.FirebirdClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>
/// A read-only session runs each command (outside the user's own transaction) in a READ ONLY transaction that is always
/// rolled back: the server refuses any write, DDL included (ADR-MDA-033). Prevents accidents only; the final authority is
/// the privileges of the user.
/// </summary>
internal sealed class FirebirdQueryExecutor(FirebirdProvider provider) : AdoNetQueryExecutor(provider)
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

        await using var guard = await BeginReadOnlyAsync(connection, cancellationToken).ConfigureAwait(false);
        try
        {
            return await base.ExecuteCoreAsync(session, connection, guard, command, cancellationToken).ConfigureAwait(false);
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

        await using var guard = await BeginReadOnlyAsync(connection, cancellationToken).ConfigureAwait(false);
        try
        {
            return await base.StreamCoreAsync(session, connection, guard, command, sink, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await RollbackAsync(guard).ConfigureAwait(false);
        }
    }

    private static async Task<DbTransaction> BeginReadOnlyAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        var fb = (FbConnection)connection;
        var options = new FbTransactionOptions
        {
            TransactionBehavior = FbTransactionBehavior.Read | FbTransactionBehavior.ReadCommitted | FbTransactionBehavior.RecVersion | FbTransactionBehavior.NoWait,
        };
        return await fb.BeginTransactionAsync(options, cancellationToken).ConfigureAwait(false);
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
