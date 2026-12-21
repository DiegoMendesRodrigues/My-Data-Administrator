using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Keyspaces, tables, materialized views, columns and secondary indexes, from the schema the driver keeps. The system keyspaces
/// (<c>system*</c>) are left out. Partition and clustering columns are reported as the key, in order.
/// </summary>
internal sealed class CassandraMetadataProvider : IMetadataProvider
{
    private static readonly IReadOnlyDictionary<string, string?> NoProperties = new Dictionary<string, string?>();

    public Task<Result<IReadOnlyList<DatabaseObject>>> GetChildrenAsync(
        IDatabaseSession session, MetadataQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(query);
        if (session is not CassandraSession cassandra)
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.SessionMismatch);
        }

        if (!cassandra.IsOpen)
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.SessionClosed);
        }

        try
        {
            var metadata = cassandra.Cluster.Metadata;
            List<DatabaseObject> objects;
            if (query.ParentId is null)
            {
                IEnumerable<string> names = cassandra.Keyspace is { } only ? [only] : metadata.GetKeyspaces().Where(k => !k.StartsWith("system", StringComparison.Ordinal));
                objects = [.. names.Order(StringComparer.OrdinalIgnoreCase)
                    .Select(k => new DatabaseObject(CassandraObjectId.Keyspace(k), k, DatabaseObjectKind.Catalog, null, null, null, null, null, null, NoProperties))];
            }
            else if (CassandraObjectId.TryParseKeyspace(query.ParentId, out var keyspace))
            {
                var meta = metadata.GetKeyspace(keyspace);
                if (meta is null)
                {
                    return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.ObjectNotFound);
                }

                objects =
                [
                    .. meta.GetTablesNames().Order(StringComparer.OrdinalIgnoreCase).Select(t => new DatabaseObject(
                        CassandraObjectId.Table(keyspace, t), t, DatabaseObjectKind.Table, query.ParentId, keyspace, null, null, null, null, NoProperties)),
                    .. ListViews(cassandra, keyspace).Order(StringComparer.OrdinalIgnoreCase).Select(v => new DatabaseObject(
                        CassandraObjectId.View(keyspace, v), v, DatabaseObjectKind.MaterializedView, query.ParentId, keyspace, null, null, null, null, NoProperties)),
                ];
            }
            else if (CassandraObjectId.TryParseRelation(query.ParentId, out var kind, out keyspace, out var name))
            {
                var table = kind == DatabaseObjectKind.Table ? metadata.GetTable(keyspace, name) : null;
                var view = kind == DatabaseObjectKind.MaterializedView ? metadata.GetMaterializedView(keyspace, name) : null;
                var columns = table?.TableColumns ?? view?.TableColumns;
                if (columns is null)
                {
                    return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.ObjectNotFound);
                }

                var keys = (table?.PartitionKeys ?? view!.PartitionKeys).Select(c => c.Name)
                    .Concat((table?.ClusteringKeys ?? view!.ClusteringKeys).Select(c => c.Item1.Name)).ToHashSet(StringComparer.Ordinal);
                objects = [.. columns.Select(c => new DatabaseObject(
                    query.ParentId + "/column/" + Uri.EscapeDataString(c.Name), c.Name, DatabaseObjectKind.Column, query.ParentId, keyspace,
                    c.TypeCode.ToString().ToLowerInvariant(), !keys.Contains(c.Name),
                    false, // Browsing pages by offset, so no column may be reported as the key (the use case would page by key).
                    c.TypeCode.ToString().ToLowerInvariant(),
                    keys.Contains(c.Name) ? new Dictionary<string, string?> { ["key"] = "true" } : NoProperties))];
                if (table is not null)
                {
                    objects.AddRange(table.Indexes.Values.Select(i => new DatabaseObject(
                        query.ParentId + "/index/" + Uri.EscapeDataString(i.Name), i.Name, DatabaseObjectKind.Index, query.ParentId, keyspace, null, null, null, null,
                        new Dictionary<string, string?> { ["target"] = i.Target, ["kind"] = i.Kind.ToString() })));
                }
            }
            else
            {
                return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.ObjectNotFound);
            }

            IEnumerable<DatabaseObject> result = objects;
            if (query.Kind is { } filterKind)
            {
                result = result.Where(o => o.Kind == filterKind);
            }

            if (!string.IsNullOrWhiteSpace(query.SearchText))
            {
                result = result.Where(o => o.Name.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase));
            }

            return Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success([.. result]));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.From(ex, cancellationToken.IsCancellationRequested));
        }
    }

    private static IEnumerable<string> ListViews(CassandraSession session, string keyspace)
    {
        var statement = new SimpleStatement("SELECT view_name FROM system_schema.views WHERE keyspace_name = ?", keyspace);
        return [.. session.Driver.Execute(statement).Select(r => r.GetValue<string>("view_name"))];
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CassandraErrors.Unsupported("create scripts"));
}
