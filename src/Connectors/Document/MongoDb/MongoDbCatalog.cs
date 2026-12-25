using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>Databases, users and the server of MongoDB and FerretDB (ADR-MDA-071), with read-only commands.</summary>
internal static class MongoDbCatalog
{
    public static ReadOnlyCatalogProvider Build() => new(
        MongoDbErrors.From,
        new(CatalogFolderKind.Databases, CatalogGroup.Database, DatabasesAsync),
        new(CatalogFolderKind.Users, CatalogGroup.Database, UsersAsync),
        new(CatalogFolderKind.ServerProperties, CatalogGroup.SystemInfo, ServerAsync));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> DatabasesAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        using var cursor = await mongo.Client.ListDatabasesAsync(cancellationToken).ConfigureAwait(false);
        var databases = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
        return databases.Select(d => Item(
            ("name", d.GetValue("name", "").ToString()),
            ("size", d.TryGetValue("sizeOnDisk", out var size) ? size.ToString() : null),
            ("empty", d.TryGetValue("empty", out var empty) ? empty.ToString() : null))).ToArray();
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> UsersAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        var answer = await mongo.Client.GetDatabase("admin")
            .RunCommandAsync<BsonDocument>(new BsonDocument("usersInfo", new BsonDocument("forAllDBs", true)), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return answer.GetValue("users", new BsonArray()).AsBsonArray.OfType<BsonDocument>().Select(u => Item(
            ("item_key", u.GetValue("_id", u.GetValue("user", "")).ToString()),
            ("name", u.GetValue("user", "").ToString()),
            ("database", u.GetValue("db", "").ToString()),
            ("roles", string.Join(", ", u.GetValue("roles", new BsonArray()).AsBsonArray.OfType<BsonDocument>()
                .Select(r => r.GetValue("role", "") + "@" + r.GetValue("db", "")))))).ToArray();
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ServerAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not MongoDbSession mongo)
        {
            return MongoDbErrors.SessionMismatch;
        }

        var info = await mongo.Client.GetDatabase("admin")
            .RunCommandAsync<BsonDocument>(new BsonDocument("buildInfo", 1), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return info.Elements.Where(e => e.Name != "ok" && !e.Value.IsBsonDocument)
            .Select(e => Item(("name", e.Name), ("value", e.Value.ToString()))).ToArray();
    }
}
