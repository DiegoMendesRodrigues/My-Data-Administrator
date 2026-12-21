using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Databases, collections, inferred fields and indexes. MongoDB has no schema: fields come from a sample of
/// <see cref="SampleSize"/> documents, so rare fields may be missing (capability <c>Partial</c>).
/// </summary>
internal sealed class MongoDbMetadataProvider : IMetadataProvider
{
    /// <summary>Documents read to infer the fields of a collection.</summary>
    internal const int SampleSize = 100;

    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        if (!mongo.IsOpen)
        {
            return MongoDbErrors.SessionClosed;
        }

        try
        {
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                objects = await ListDatabasesAsync(mongo, cancellationToken).ConfigureAwait(false);
            }
            else if (MongoDbObjectId.TryParseDatabase(query.ParentId, out var database))
            {
                objects = await ListCollectionsAsync(mongo, database, cancellationToken).ConfigureAwait(false);
            }
            else if (MongoDbObjectId.TryParseCollection(query.ParentId, out database, out var collection))
            {
                objects = [];
                if (query.Kind is null or DatabaseObjectKind.Column)
                {
                    objects.AddRange(await InferFieldsAsync(mongo, query.ParentId, database, collection, cancellationToken).ConfigureAwait(false));
                }

                if (query.Kind is null or DatabaseObjectKind.Index)
                {
                    objects.AddRange(await ListIndexesAsync(mongo, query.ParentId, database, collection, cancellationToken).ConfigureAwait(false));
                }
            }
            else
            {
                return MongoDbErrors.ObjectNotFound;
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
            return MongoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(MongoDbErrors.Unsupported("create scripts"));

    private static async Task<List<DatabaseObject>> ListDatabasesAsync(MongoDbSession session, CancellationToken cancellationToken)
    {
        IEnumerable<string> names;
        if (session.Database is { } only)
        {
            names = [only];
        }
        else
        {
            using var cursor = await session.Client.ListDatabaseNamesAsync(cancellationToken).ConfigureAwait(false);
            names = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
        }

        return [.. names.Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => new DatabaseObject(MongoDbObjectId.Database(n), n, DatabaseObjectKind.Catalog, null, null, null, null, null, null, NoProperties))];
    }

    private static async Task<List<DatabaseObject>> ListCollectionsAsync(MongoDbSession session, string database, CancellationToken cancellationToken)
    {
        using var cursor = await session.Client.GetDatabase(database).ListCollectionsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var documents = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
        var parent = MongoDbObjectId.Database(database);
        return [.. documents
            .Select(d => (Name: d["name"].AsString, IsView: d.TryGetValue("type", out var t) && t.IsString && t.AsString == "view"))
            .Where(c => !c.Name.StartsWith("system.", StringComparison.Ordinal))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new DatabaseObject(
                MongoDbObjectId.Collection(database, c.Name), c.Name, c.IsView ? DatabaseObjectKind.View : DatabaseObjectKind.Table,
                parent, database, null, null, null, null, NoProperties))];
    }

    private static async Task<List<DatabaseObject>> InferFieldsAsync(
        MongoDbSession session, string parentId, string database, string collection, CancellationToken cancellationToken)
    {
        var sample = await session.Client.GetDatabase(database).GetCollection<BsonDocument>(collection)
            .Find(FilterDefinition<BsonDocument>.Empty).Limit(SampleSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        var (columns, _) = MongoDbQueryExecutor.Tabulate(sample);

        // _id is unique but its type may be an ObjectId: pagination uses offsets, so no field is reported as a key.
        return [.. columns.Select(c => new DatabaseObject(
            parentId + "/field/" + Uri.EscapeDataString(c.Name), c.Name, DatabaseObjectKind.Column, parentId, database,
            c.ProviderType, c.Name != "_id", false, c.ProviderType, NoProperties))];
    }

    private static async Task<List<DatabaseObject>> ListIndexesAsync(
        MongoDbSession session, string parentId, string database, string collection, CancellationToken cancellationToken)
    {
        using var cursor = await session.Client.GetDatabase(database).GetCollection<BsonDocument>(collection).Indexes
            .ListAsync(cancellationToken).ConfigureAwait(false);
        var indexes = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. indexes.Select(i =>
        {
            var name = i["name"].AsString;
            var props = new Dictionary<string, string?>
            {
                ["unique"] = (i.TryGetValue("unique", out var u) && u.ToBoolean()) ? "true" : "false",
                ["keys"] = i.TryGetValue("key", out var k) ? k.ToString() : null,
            };
            return new DatabaseObject(parentId + "/index/" + Uri.EscapeDataString(name), name, DatabaseObjectKind.Index, parentId, database, null, null, null, null, props);
        })];
    }
}
