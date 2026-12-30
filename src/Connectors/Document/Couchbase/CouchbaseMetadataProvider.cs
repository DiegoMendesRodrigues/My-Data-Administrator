using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Buckets, scopes, collections and inferred fields. Couchbase has no schema: fields come from a sample of
/// <see cref="SampleSize"/> documents (capability <c>Partial</c>), which needs a primary or other usable index on the collection.
/// </summary>
internal sealed class CouchbaseMetadataProvider : IMetadataProvider
{
    /// <summary>Documents read to infer the fields of a collection.</summary>
    internal const int SampleSize = 100;

    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        if (!couchbase.IsOpen)
        {
            return CouchbaseErrors.SessionClosed;
        }

        Result<List<DatabaseObject>> loaded;
        if (query.ParentId is null)
        {
            loaded = await ListBucketsAsync(couchbase, cancellationToken).ConfigureAwait(false);
        }
        else if (CouchbaseObjectId.TryParseBucket(query.ParentId, out var bucket))
        {
            loaded = await ListScopesAsync(couchbase, query.ParentId, bucket, cancellationToken).ConfigureAwait(false);
        }
        else if (CouchbaseObjectId.TryParseScope(query.ParentId, out bucket, out var scope))
        {
            loaded = await ListCollectionsAsync(couchbase, query.ParentId, bucket, scope, cancellationToken).ConfigureAwait(false);
        }
        else if (CouchbaseObjectId.TryParseCollection(query.ParentId, out bucket, out scope, out var collection))
        {
            loaded = query.Kind is null or DatabaseObjectKind.Column
                ? await InferFieldsAsync(couchbase, query.ParentId, bucket, scope, collection, cancellationToken).ConfigureAwait(false)
                : Result<List<DatabaseObject>>.Success([]);
            if (loaded.IsSuccess && query.Kind is null or DatabaseObjectKind.Index)
            {
                var indexes = await ListIndexesAsync(couchbase, query.ParentId, bucket, scope, collection, cancellationToken).ConfigureAwait(false);
                if (indexes.IsFailure)
                {
                    loaded = indexes;
                }
                else
                {
                    loaded.Value.AddRange(indexes.Value);
                }
            }
        }
        else
        {
            return CouchbaseErrors.ObjectNotFound;
        }

        if (loaded.IsFailure)
        {
            return loaded.IsCancelled ? Result<IReadOnlyList<DatabaseObject>>.Cancelled() : loaded.Error!;
        }

        return MetadataFilter.Apply(loaded.Value, query);
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CouchbaseErrors.Unsupported("create scripts"));

    private static async Task<Result<List<DatabaseObject>>> ListBucketsAsync(CouchbaseSession session, CancellationToken cancellationToken)
    {
        IEnumerable<string> names;
        if (session.Bucket is { } only)
        {
            names = [only];
        }
        else
        {
            var response = await CouchbaseHttp.GetAsync(session.Management, "pools/default/buckets", cancellationToken).ConfigureAwait(false);
            if (response.IsFailure)
            {
                return response.IsCancelled ? Result<List<DatabaseObject>>.Cancelled() : response.Error!;
            }

            using (response.Value)
            {
                names = [.. response.Value.RootElement.EnumerateArray().Select(b => b.GetProperty("name").GetString()!)];
            }
        }

        return Result<List<DatabaseObject>>.Success([.. names.Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => new DatabaseObject(CouchbaseObjectId.Bucket(n), n, DatabaseObjectKind.Catalog, null, null, null, null, null, null, NoProperties))]);
    }

    private static async Task<Result<JsonDocument>> ScopesAsync(CouchbaseSession session, string bucket, CancellationToken cancellationToken) =>
        await CouchbaseHttp.GetAsync(session.Management, $"pools/default/buckets/{Uri.EscapeDataString(bucket)}/scopes", cancellationToken).ConfigureAwait(false);

    private static async Task<Result<List<DatabaseObject>>> ListScopesAsync(
        CouchbaseSession session, string parentId, string bucket, CancellationToken cancellationToken)
    {
        var response = await ScopesAsync(session, bucket, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<List<DatabaseObject>>.Cancelled() : response.Error!;
        }

        using (response.Value)
        {
            return Result<List<DatabaseObject>>.Success([.. response.Value.RootElement.GetProperty("scopes").EnumerateArray()
                .Select(s => s.GetProperty("name").GetString()!).Order(StringComparer.OrdinalIgnoreCase)
                .Select(n => new DatabaseObject(CouchbaseObjectId.Scope(bucket, n), n, DatabaseObjectKind.Schema, parentId, bucket, null, null, null, null, NoProperties))]);
        }
    }

    private static async Task<Result<List<DatabaseObject>>> ListCollectionsAsync(
        CouchbaseSession session, string parentId, string bucket, string scope, CancellationToken cancellationToken)
    {
        var response = await ScopesAsync(session, bucket, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<List<DatabaseObject>>.Cancelled() : response.Error!;
        }

        using (response.Value)
        {
            var match = response.Value.RootElement.GetProperty("scopes").EnumerateArray()
                .Where(s => s.GetProperty("name").GetString() == scope).Cast<JsonElement?>().FirstOrDefault();
            if (match is null)
            {
                return CouchbaseErrors.ObjectNotFound;
            }

            return Result<List<DatabaseObject>>.Success([.. match.Value.GetProperty("collections").EnumerateArray()
                .Select(c => c.GetProperty("name").GetString()!).Order(StringComparer.OrdinalIgnoreCase)
                .Select(n => new DatabaseObject(
                    CouchbaseObjectId.Collection(bucket, scope, n), n, DatabaseObjectKind.Table, parentId, bucket + "." + scope, null, null, null, null, NoProperties))]);
        }
    }

    private static async Task<Result<List<DatabaseObject>>> ListIndexesAsync(
        CouchbaseSession session, string parentId, string bucket, string scope, string collection, CancellationToken cancellationToken)
    {
        // Indexes of the default collection are recorded with the bucket as keyspace.
        const string statement = "SELECT i.name FROM system:indexes AS i WHERE (i.bucket_id = $b AND i.scope_id = $s AND i.keyspace_id = $c) "
            + "OR (i.bucket_id IS MISSING AND i.keyspace_id = $b AND $s = '_default' AND $c = '_default')";
        var parameters = new Dictionary<string, object?> { ["b"] = bucket, ["s"] = scope, ["c"] = collection };
        var response = await CouchbaseHttp.QueryAsync(session.Query, statement, parameters, 60, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<List<DatabaseObject>>.Cancelled() : response.Error!;
        }

        using (response.Value)
        {
            return Result<List<DatabaseObject>>.Success([.. response.Value.RootElement.GetProperty("results").EnumerateArray()
                .Select(r => r.GetProperty("name").GetString()!).Order(StringComparer.OrdinalIgnoreCase)
                .Select(n => new DatabaseObject(
                    parentId + "/index/" + Uri.EscapeDataString(n), n, DatabaseObjectKind.Index, parentId, bucket + "." + scope, null, null, null, null, NoProperties))]);
        }
    }

    private static async Task<Result<List<DatabaseObject>>> InferFieldsAsync(
        CouchbaseSession session, string parentId, string bucket, string scope, string collection, CancellationToken cancellationToken)
    {
        var statement = $"SELECT META(x).id AS `_id`, x.* FROM {CouchbaseObjectId.Keyspace(bucket, scope, collection)} AS x LIMIT {SampleSize}";
        var response = await CouchbaseHttp.QueryAsync(session.Query, statement, new Dictionary<string, object?>(), 60, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<List<DatabaseObject>>.Cancelled() : response.Error!;
        }

        using (response.Value)
        {
            var sample = response.Value.RootElement.TryGetProperty("results", out var results)
                ? results.EnumerateArray().Select(r => r.Clone()).ToList()
                : [];
            var (columns, _) = JsonTable.TabulateObjects(sample, "_id");

            // Pagination uses offsets, so no field is reported as a key.
            return Result<List<DatabaseObject>>.Success([.. columns.Select(c => new DatabaseObject(
                parentId + "/field/" + Uri.EscapeDataString(c.Name), c.Name, DatabaseObjectKind.Column, parentId, bucket + "." + scope,
                c.ProviderType, c.Name != "_id", false, c.ProviderType, NoProperties))]);
        }
    }
}
