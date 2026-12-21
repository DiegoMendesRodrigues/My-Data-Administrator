using System.Text.Json;
using Microsoft.Azure.Cosmos;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Databases, containers and inferred fields. Cosmos DB has no schema: the fields come from a sample of <see cref="SampleSize"/> items
/// (capability <c>Partial</c>). The partition key path and the indexing policy appear as properties.
/// </summary>
internal sealed class CosmosDbMetadataProvider : IMetadataProvider
{
    /// <summary>Items read to infer the fields of a container.</summary>
    internal const int SampleSize = 100;

    private static readonly string[] SystemProperties = ["_rid", "_self", "_etag", "_attachments", "_ts"];

    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not CosmosDbSession cosmos)
        {
            return CosmosDbErrors.SessionMismatch;
        }

        if (!cosmos.IsOpen)
        {
            return CosmosDbErrors.SessionClosed;
        }

        try
        {
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                objects = await ListDatabasesAsync(cosmos, cancellationToken).ConfigureAwait(false);
            }
            else if (CosmosDbObjectId.TryParseDatabase(query.ParentId, out var database))
            {
                objects = await ListContainersAsync(cosmos, query.ParentId, database, cancellationToken).ConfigureAwait(false);
            }
            else if (CosmosDbObjectId.TryParseContainer(query.ParentId, out database, out var container))
            {
                objects = await DescribeAsync(cosmos, query.ParentId, database, container, query.Kind, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                return CosmosDbErrors.ObjectNotFound;
            }

            IEnumerable<DatabaseObject> result = objects;
            if (query.Kind is { } kind)
            {
                result = result.Where(o => o.Kind == kind);
            }

            if (!string.IsNullOrWhiteSpace(query.SearchText))
            {
                result = result.Where(o => o.Name.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase));
            }

            return Result<IReadOnlyList<DatabaseObject>>.Success([.. result]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CosmosDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CosmosDbErrors.Unsupported("create scripts"));

    private static async Task<List<DatabaseObject>> ListDatabasesAsync(CosmosDbSession session, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        if (session.Database is { } only)
        {
            names.Add(only);
        }
        else
        {
            using var iterator = session.Client.GetDatabaseQueryIterator<DatabaseProperties>();
            while (iterator.HasMoreResults)
            {
                names.AddRange((await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false)).Select(d => d.Id));
            }
        }

        return [.. names.Order(StringComparer.OrdinalIgnoreCase).Select(n => new DatabaseObject(
            CosmosDbObjectId.Database(n), n, DatabaseObjectKind.Catalog, null, null, null, null, null, null, NoProperties))];
    }

    private static async Task<List<DatabaseObject>> ListContainersAsync(
        CosmosDbSession session, string parentId, string database, CancellationToken cancellationToken)
    {
        var containers = new List<ContainerProperties>();
        using var iterator = session.Client.GetDatabase(database).GetContainerQueryIterator<ContainerProperties>();
        while (iterator.HasMoreResults)
        {
            containers.AddRange(await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false));
        }

        return [.. containers.OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase).Select(c => new DatabaseObject(
            CosmosDbObjectId.Container(database, c.Id), c.Id, DatabaseObjectKind.Table, parentId, database, null, null, null, null,
            new Dictionary<string, string?> { ["partition_key"] = string.Join(", ", c.PartitionKeyPaths ?? []) }))];
    }

    private static async Task<List<DatabaseObject>> DescribeAsync(
        CosmosDbSession session, string parentId, string database, string container, DatabaseObjectKind? kind, CancellationToken cancellationToken)
    {
        var objects = new List<DatabaseObject>();
        var handle = session.Client.GetContainer(database, container);
        var properties = (await handle.ReadContainerAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Resource;
        if (kind is null or DatabaseObjectKind.Column)
        {
            var sample = new List<JsonElement>();
            using var iterator = handle.GetItemQueryStreamIterator(
                new QueryDefinition("SELECT TOP " + SampleSize + " * FROM c"), requestOptions: new QueryRequestOptions { MaxItemCount = SampleSize });
            if (iterator.HasMoreResults)
            {
                using var response = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    using var document = await JsonDocument.ParseAsync(response.Content, cancellationToken: cancellationToken).ConfigureAwait(false);
                    sample.AddRange(document.RootElement.GetProperty("Documents").EnumerateArray().Select(d => d.Clone()));
                }
            }

            var (columns, _) = CosmosDbRows.Tabulate(sample);
            var partition = (properties.PartitionKeyPaths ?? []).Select(p => p.TrimStart('/')).ToHashSet(StringComparer.Ordinal);

            // Browsing pages by offset, so no field is reported as the row key (the use case would page by key).
            objects.AddRange(columns.Where(c => !SystemProperties.Contains(c.Name)).Select(c => new DatabaseObject(
                parentId + "/field/" + Uri.EscapeDataString(c.Name), c.Name, DatabaseObjectKind.Column, parentId, database,
                c.ProviderType, c.Name != "id", false, c.ProviderType,
                partition.Contains(c.Name) ? new Dictionary<string, string?> { ["partition_key"] = "true" } : NoProperties)));
        }

        if (kind is null or DatabaseObjectKind.Index)
        {
            var policy = properties.IndexingPolicy;
            objects.AddRange((policy?.IncludedPaths ?? []).Select(p => Index(parentId, database, "included " + p.Path, "included")));
            objects.AddRange((policy?.CompositeIndexes ?? []).Select((c, i) =>
                Index(parentId, database, "composite " + (i + 1), "composite", string.Join(", ", c.Select(x => x.Path + " " + x.Order)))));
        }

        return objects;
    }

    private static DatabaseObject Index(string parentId, string database, string name, string kind, string? paths = null) => new(
        parentId + "/index/" + Uri.EscapeDataString(name), name, DatabaseObjectKind.Index, parentId, database, null, null, null, null,
        new Dictionary<string, string?> { ["kind"] = kind, ["paths"] = paths });
}
