using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using StackExchange.Redis;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Server, configuration, modules and clients of Redis and Valkey (ADR-MDA-071), with read-only commands.</summary>
internal static class RedisCatalog
{
    private static readonly string[] SecretSettings = ["pass", "auth", "secret", "key-file-pass", "masteruser"];

    public static ReadOnlyCatalogProvider Build() => new(
        RedisErrors.From,
        new(CatalogFolderKind.ServerProperties, CatalogGroup.SystemInfo, ServerAsync),
        new(CatalogFolderKind.Settings, CatalogGroup.SystemInfo, SettingsAsync),
        new(CatalogFolderKind.Plugins, CatalogGroup.SystemInfo, ModulesAsync),
        new(CatalogFolderKind.Clients, CatalogGroup.Administer, ClientsAsync));

    private static IServer Server(RedisSession session) => session.Multiplexer.GetServer(session.Multiplexer.GetEndPoints()[0]);

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ServerAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        var info = await RedisQueryExecutor.ReadInfoAsync(Server(redis), "server").WaitAsync(cancellationToken).ConfigureAwait(false);
        return info.Select(p => Item(("name", p.Key), ("value", p.Value))).ToArray();
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> SettingsAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        var settings = await Server(redis).ConfigGetAsync().WaitAsync(cancellationToken).ConfigureAwait(false);

        // Passwords of the server come in the same answer: they never leave the connector.
        return settings.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => Item(
            ("name", s.Key),
            ("value", s.Value.Length > 0 && SecretSettings.Any(x => s.Key.Contains(x, StringComparison.OrdinalIgnoreCase)) ? "********" : s.Value))).ToArray();
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ModulesAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        var answer = await Server(redis).ExecuteAsync("MODULE", "LIST").WaitAsync(cancellationToken).ConfigureAwait(false);
        var modules = new List<CatalogItem>();
        foreach (var module in (RedisResult[]?)answer ?? [])
        {
            var pairs = (RedisResult[]?)module ?? [];
            var columns = new List<(string, object?)>();
            for (var i = 0; i + 1 < pairs.Length; i += 2)
            {
                columns.Add(((string?)pairs[i] ?? string.Empty, pairs[i + 1].ToString()));
            }

            modules.Add(CatalogItem.FromColumns(columns));
        }

        return modules;
    }

    private static async Task<Result<IReadOnlyList<CatalogItem>>> ClientsAsync(IDatabaseSession session, CancellationToken cancellationToken)
    {
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        var clients = await Server(redis).ClientListAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return clients.Select(c => Item(
            ("item_key", c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("name", c.Address?.ToString() ?? c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("client_name", c.Name),
            ("database", c.Database),
            ("age_seconds", c.AgeSeconds),
            ("idle_seconds", c.IdleSeconds),
            ("last_command", c.LastCommand))).ToArray();
    }
}
