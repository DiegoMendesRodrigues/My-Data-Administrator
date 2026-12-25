using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using static MyDataAdministrator.Connectors.Common.ReadOnlyCatalogProvider;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>Databases, active tasks and the server of CouchDB (ADR-MDA-071), with GET requests.</summary>
internal static class CouchDbCatalog
{
    public static ReadOnlyCatalogProvider Build() => new(
        CouchDbErrors.From,
        new(CatalogFolderKind.Databases, CatalogGroup.Database, (s, ct) => GetAsync(s, "/_all_dbs", root =>
            root.EnumerateArray().Select(d => Item(("name", d.GetString()))).ToArray(), ct)),
        new(CatalogFolderKind.ActiveTasks, CatalogGroup.Administer, (s, ct) => GetAsync(s, "/_active_tasks", root =>
            root.EnumerateArray().Select((t, i) => CatalogItem.FromColumns(
                new (string, object?)[]
                {
                    ("item_key", i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    ("name", t.TryGetProperty("type", out var type) ? type.GetString() : "task"),
                }.Concat(t.EnumerateObject().Where(p => p.Name != "type").Select(p => (p.Name, (object?)p.Value.ToString()))))).ToArray(), ct)),
        new(CatalogFolderKind.ServerProperties, CatalogGroup.SystemInfo, (s, ct) => GetAsync(s, "/", root =>
            root.EnumerateObject().Select(p => Item(("name", p.Name), ("value", p.Value.ToString()))).ToArray(), ct)));

    private static async Task<Result<IReadOnlyList<CatalogItem>>> GetAsync(
        IDatabaseSession session, string path, Func<JsonElement, IReadOnlyList<CatalogItem>> map, CancellationToken cancellationToken)
    {
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        var response = await CouchDbHttp.GetAsync(couch.Client, path, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.IsCancelled ? Result<IReadOnlyList<CatalogItem>>.Cancelled() : response.Error!;
        }

        using var document = response.Value;
        return Result<IReadOnlyList<CatalogItem>>.Success(map(document.RootElement));
    }
}
