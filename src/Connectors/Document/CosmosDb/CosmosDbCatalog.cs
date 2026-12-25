using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>Databases of Cosmos DB and their containers (ADR-MDA-071).</summary>
internal static class CosmosDbCatalog
{
    public static ReadOnlyCatalogProvider Build() => new(
        CosmosDbErrors.From,
        new ReadOnlyCatalogFolder(CatalogFolderKind.Containers, CatalogGroup.Database, ContainersAsync));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ContainersAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        var databases = new List<string>();
        if (cosmos.Database is { Length: > 0 } only)
        {
            databases.Add(only);
        }
        else
        {
            using var iterator = cosmos.Client.GetDatabaseQueryIterator<DatabaseProperties>();
            while (iterator.HasMoreResults)
            {
                databases.AddRange((await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false)).Select(d => d.Id));
            }
        }

        var containers = new List<CatalogItem>();
        foreach (var database in databases)
        {
            using var iterator = cosmos.Client.GetDatabase(database).GetContainerQueryIterator<ContainerProperties>();
            while (iterator.HasMoreResults)
            {
                containers.AddRange((await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false)).Select(c => Item(
                    ("item_key", database + "/" + c.Id),
                    ("name", c.Id),
                    ("database", database),
                    ("partition_key", c.PartitionKeyPath),
                    ("default_ttl", c.DefaultTimeToLive))));
            }
        }

        return containers;
    }
}
