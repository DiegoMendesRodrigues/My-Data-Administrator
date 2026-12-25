using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Bucket details of Couchbase (ADR-MDA-071), from the cluster manager.</summary>
internal static class CouchbaseCatalog
{
    public static ReadOnlyCatalogProvider Build() => new(
        CouchbaseErrors.From,
        new ReadOnlyCatalogFolder(CatalogFolderKind.Containers, CatalogGroup.Database, BucketsAsync));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> BucketsAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        var response = await CouchbaseHttp.GetAsync(couchbase.Management, "/pools/default/buckets", cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<IReadOnlyList<CatalogItem>>.Cancelled() : response.Error!;
        }

        using var document = response.Value;
        return document.RootElement.EnumerateArray().Select(b => Item(
            ("name", b.GetProperty("name").GetString()),
            ("type", b.TryGetProperty("bucketType", out var type) ? type.ToString() : null),
            ("replicas", b.TryGetProperty("replicaNumber", out var replicas) ? replicas.ToString() : null),
            ("items", b.TryGetProperty("basicStats", out var stats) && stats.TryGetProperty("itemCount", out var count) ? count.ToString() : null))).ToArray();
    }
}
