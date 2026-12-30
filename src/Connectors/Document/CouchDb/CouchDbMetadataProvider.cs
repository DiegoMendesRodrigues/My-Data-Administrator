using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Databases (shown as tables of documents), inferred fields and Mango indexes. CouchDB has no schema: fields come from a sample of
/// <see cref="SampleSize"/> documents, so rare fields may be missing (capability <c>Partial</c>). System databases (<c>_users</c>
/// and the like) are left out.
/// </summary>
internal sealed class CouchDbMetadataProvider : IMetadataProvider
{
    /// <summary>Documents read to infer the fields of a database.</summary>
    internal const int SampleSize = 100;

    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public async Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not CouchDbSession couch)
        {
            return CouchDbErrors.SessionMismatch;
        }

        if (!couch.IsOpen)
        {
            return CouchDbErrors.SessionClosed;
        }

        try
        {
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                var listed = await ListDatabasesAsync(couch, cancellationToken).ConfigureAwait(false);
                if (listed.IsFailure)
                {
                    return listed.Error!;
                }

                objects = listed.Value;
            }
            else if (CouchDbObjectId.TryParseDatabase(query.ParentId, out var database))
            {
                objects = [];
                if (query.Kind is null or DatabaseObjectKind.Column)
                {
                    var fields = await InferFieldsAsync(couch, query.ParentId, database, cancellationToken).ConfigureAwait(false);
                    if (fields.IsFailure)
                    {
                        return fields.Error!;
                    }

                    objects.AddRange(fields.Value);
                }

                if (query.Kind is null or DatabaseObjectKind.View)
                {
                    var designs = await ListDesignDocumentsAsync(couch, query.ParentId, database, cancellationToken).ConfigureAwait(false);
                    if (designs.IsFailure)
                    {
                        return designs.Error!;
                    }

                    objects.AddRange(designs.Value);
                }

                if (query.Kind is null or DatabaseObjectKind.Index)
                {
                    var indexes = await ListIndexesAsync(couch, query.ParentId, database, cancellationToken).ConfigureAwait(false);
                    if (indexes.IsFailure)
                    {
                        return indexes.Error!;
                    }

                    objects.AddRange(indexes.Value);
                }
            }
            else
            {
                return CouchDbErrors.ObjectNotFound;
            }

            return MetadataFilter.Apply(objects, query);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CouchDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CouchDbErrors.Unsupported("create scripts"));

    private static async Task<Result<List<DatabaseObject>>> ListDatabasesAsync(CouchDbSession session, CancellationToken cancellationToken)
    {
        IEnumerable<string> names;
        if (session.Database is { } only)
        {
            names = [only];
        }
        else
        {
            var response = await CouchDbHttp.GetAsync(session.Client, "/_all_dbs", cancellationToken).ConfigureAwait(false);
            if (response.IsFailure)
            {
                return response.Error!;
            }

            using (response.Value)
            {
                names = [.. response.Value.RootElement.EnumerateArray().Select(e => e.GetString()!).Where(n => !n.StartsWith('_'))];
            }
        }

        return Result<List<DatabaseObject>>.Success([.. names.Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => new DatabaseObject(CouchDbObjectId.Database(n), n, DatabaseObjectKind.Table, null, null, null, null, null, null, NoProperties))]);
    }

    private static async Task<Result<List<DatabaseObject>>> InferFieldsAsync(
        CouchDbSession session, string parentId, string database, CancellationToken cancellationToken)
    {
        var body = $"{{\"selector\":{{}},\"limit\":{SampleSize}}}";
        var response = await CouchDbHttp.FindAsync(session.Client, database, body, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            var sample = response.Value.RootElement.TryGetProperty("docs", out var docs) ? docs.EnumerateArray().Select(d => d.Clone()).ToList() : [];
            var (columns, _) = JsonTable.TabulateObjects(sample, "_id");

            // Pagination uses offsets, so no field is reported as a key.
            return Result<List<DatabaseObject>>.Success([.. columns.Select(c => new DatabaseObject(
                parentId + "/field/" + Uri.EscapeDataString(c.Name), c.Name, DatabaseObjectKind.Column, parentId, null,
                c.ProviderType, c.Name != "_id", false, c.ProviderType, NoProperties))]);
        }
    }

    // Design documents written by hand; the ones behind Mango indexes show as indexes.
    private static async Task<Result<List<DatabaseObject>>> ListDesignDocumentsAsync(
        CouchDbSession session, string parentId, string database, CancellationToken cancellationToken)
    {
        var response = await CouchDbHttp.GetAsync(
            session.Client, Uri.EscapeDataString(database) + "/_design_docs?include_docs=true", cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            var list = new List<DatabaseObject>();
            foreach (var row in response.Value.RootElement.GetProperty("rows").EnumerateArray())
            {
                var id = row.GetProperty("id").GetString() ?? string.Empty;
                if (!id.StartsWith("_design/", StringComparison.Ordinal)
                    || (row.TryGetProperty("doc", out var document) && document.TryGetProperty("language", out var language)
                        && language.GetString() == "query"))
                {
                    continue;
                }

                var name = id["_design/".Length..];
                list.Add(new DatabaseObject(
                    CouchDbObjectId.Child(parentId, "view", name), name, DatabaseObjectKind.View, parentId, null, null, null, null, null, NoProperties));
            }

            return Result<List<DatabaseObject>>.Success(list);
        }
    }

    private static async Task<Result<List<DatabaseObject>>> ListIndexesAsync(
        CouchDbSession session, string parentId, string database, CancellationToken cancellationToken)
    {
        var response = await CouchDbHttp.GetAsync(session.Client, Uri.EscapeDataString(database) + "/_index", cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Error!;
        }

        using (response.Value)
        {
            var list = new List<DatabaseObject>();
            if (response.Value.RootElement.TryGetProperty("indexes", out var indexes))
            {
                foreach (var index in indexes.EnumerateArray())
                {
                    var name = index.GetProperty("name").GetString() ?? string.Empty;
                    var type = index.TryGetProperty("type", out var t) ? t.GetString() : null;
                    var fields = index.TryGetProperty("def", out var def) && def.TryGetProperty("fields", out var f) ? f.GetRawText() : null;
                    var props = new Dictionary<string, string?> { ["type"] = type, ["fields"] = fields };
                    list.Add(new DatabaseObject(
                        parentId + "/index/" + Uri.EscapeDataString(name), name, DatabaseObjectKind.Index, parentId, null, null, null, null, null, props));
                }
            }

            return Result<List<DatabaseObject>>.Success(list);
        }
    }
}
