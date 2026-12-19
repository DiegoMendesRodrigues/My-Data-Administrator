using System.Data.Common;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Runs commands on DuckDB. The driver ignores cancellation tokens, so the token interrupts the
/// running query through <see cref="DbCommand.Cancel"/>.
/// </summary>
internal sealed class DuckDbQueryExecutor(DuckDbProvider provider) : AdoNetQueryExecutor(provider)
{
    protected override async Task<Result<QueryExecutionResult>> ExecuteCoreAsync(
        AdoNetSession session,
        DbConnection connection,
        DbTransaction? transaction,
        DatabaseCommand command,
        CancellationToken cancellationToken)
    {
        await using var dbCommand = CreateCommand(connection, transaction, command);
        var registration = cancellationToken.Register(static state => ((DbCommand)state!).Cancel(), dbCommand);
        await using (registration.ConfigureAwait(false))
        {
            return await ReadResultsAsync(dbCommand, stopEarly: transaction is null, cancellationToken).ConfigureAwait(false);
        }
    }
}
