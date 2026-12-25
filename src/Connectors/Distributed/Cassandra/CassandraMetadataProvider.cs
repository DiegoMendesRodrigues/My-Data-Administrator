using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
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

                objects = query.Kind == DatabaseObjectKind.Index ? ListIndexes(cassandra, keyspace)
                    : query.Kind == DatabaseObjectKind.DataType ? ListTypes(cassandra, keyspace, query.ParentId)
                    : query.Kind == DatabaseObjectKind.Aggregate ? ListAggregates(cassandra, keyspace, query.ParentId) :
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
                    objects.AddRange(table.Indexes.Values.Select(i => Index(keyspace, name, i.Name, i.Target, i.Kind.ToString())));
                }
            }
            else
            {
                return Task.FromResult<Result<IReadOnlyList<DatabaseObject>>>(CassandraErrors.ObjectNotFound);
            }

            return Task.FromResult(MetadataFilter.Apply(objects, query));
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

    private static List<DatabaseObject> ListTypes(CassandraSession session, string keyspace, string parentId)
    {
        var statement = new SimpleStatement("SELECT type_name FROM system_schema.types WHERE keyspace_name = ?", keyspace);
        return [.. session.Driver.Execute(statement)
            .Select(r => r.GetValue<string>("type_name"))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => new DatabaseObject(
                parentId + "/datatype/" + Uri.EscapeDataString(n), n, DatabaseObjectKind.DataType, parentId, keyspace, null, null, null, null, NoProperties))];
    }

    // Aggregates can be overloaded, so the argument types are part of the name.
    private static List<DatabaseObject> ListAggregates(CassandraSession session, string keyspace, string parentId)
    {
        var statement = new SimpleStatement("SELECT aggregate_name, argument_types FROM system_schema.aggregates WHERE keyspace_name = ?", keyspace);
        return [.. session.Driver.Execute(statement)
            .Select(r => $"{r.GetValue<string>("aggregate_name")}({string.Join(", ", r.GetValue<IEnumerable<string>>("argument_types"))})")
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(n => new DatabaseObject(
                parentId + "/aggregate/" + Uri.EscapeDataString(n), n, DatabaseObjectKind.Aggregate, parentId, keyspace, null, null, null, null, NoProperties))];
    }

    // The indexes of every table of the keyspace, in one query: the driver keeps them per table.
    private static List<DatabaseObject> ListIndexes(CassandraSession session, string keyspace)
    {
        var statement = new SimpleStatement("SELECT table_name, index_name, kind, options FROM system_schema.indexes WHERE keyspace_name = ?", keyspace);
        return [.. session.Driver.Execute(statement)
            .Select(r =>
            {
                var options = r.GetValue<IDictionary<string, string>>("options");

                // The catalog says COMPOSITES where the driver says Composites.
                var kind = r.GetValue<string>("kind");
                return Index(
                    keyspace, r.GetValue<string>("table_name"), r.GetValue<string>("index_name"),
                    options is not null && options.TryGetValue("target", out var target) ? target : null,
                    kind.Length == 0 ? kind : kind[..1] + kind[1..].ToLowerInvariant());
            })
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)];
    }

    private static DatabaseObject Index(string keyspace, string table, string name, string? target, string kind)
    {
        var parent = CassandraObjectId.Table(keyspace, table);
        return new DatabaseObject(
            parent + "/index/" + Uri.EscapeDataString(name), name, DatabaseObjectKind.Index, parent, keyspace, null, null, null, null,
            new Dictionary<string, string?> { ["target"] = target, ["kind"] = kind, [DatabaseObject.TableProperty] = table });
    }

    public Task<Result<string>> GetCreateScriptAsync(IDatabaseSession session, string objectId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(CassandraErrors.Unsupported("create scripts"));
}
