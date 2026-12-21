using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Databases with keys, one "keys" table per database, and its three fixed columns.</summary>
internal sealed class RedisMetadataProvider : IMetadataProvider
{
    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        if (!redis.IsOpen)
        {
            return RedisErrors.SessionClosed;
        }

        try
        {
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                objects = await ListDatabasesAsync(redis).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else if (RedisObjectId.TryParseDatabase(query.ParentId, out var number))
            {
                objects = [new DatabaseObject(RedisObjectId.Keys(number), "keys", DatabaseObjectKind.Table, query.ParentId, number.ToString(CultureInfo.InvariantCulture), null, null, null, null, NoProperties)];
            }
            else if (RedisObjectId.TryParseKeys(query.ParentId, out number))
            {
                objects =
                [
                    Column(query.ParentId, "key", "string", false),
                    Column(query.ParentId, "type", "string", false),
                    Column(query.ParentId, "ttl_seconds", "int64", true),
                ];
            }
            else
            {
                return RedisErrors.ObjectNotFound;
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
            return RedisErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(RedisErrors.Unsupported("create scripts"));

    private static DatabaseObject Column(string parentId, string name, string type, bool nullable) =>
        new(parentId + "/" + name, name, DatabaseObjectKind.Column, parentId, null, type, nullable, false, type, NoProperties);

    private static async Task<List<DatabaseObject>> ListDatabasesAsync(RedisSession session)
    {
        var numbers = new SortedSet<int>();
        if (session.Database is { } only)
        {
            numbers.Add(only);
        }
        else
        {
            var server = session.Multiplexer.GetServer(session.Multiplexer.GetEndPoints()[0]);
            var info = await server.InfoAsync("keyspace").ConfigureAwait(false);
            foreach (var pair in info.SelectMany(g => g))
            {
                if (pair.Key.StartsWith("db", StringComparison.Ordinal)
                    && int.TryParse(pair.Key.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    numbers.Add(number);
                }
            }

            if (numbers.Count == 0)
            {
                numbers.Add(0);
            }
        }

        return [.. numbers.Select(n => new DatabaseObject(
            RedisObjectId.Database(n), "db" + n.ToString(CultureInfo.InvariantCulture), DatabaseObjectKind.Catalog, null, null, null, null, null, null, NoProperties))];
    }
}
