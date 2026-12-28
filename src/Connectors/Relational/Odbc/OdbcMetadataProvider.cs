using System.Data;
using System.Data.Common;
using System.Globalization;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>
/// Metadata from the schema collections of the driver (<c>GetSchema</c>): schemas, tables, views and columns, as far as the
/// driver reports them. Keys and indexes are not read. Object IDs: <c>kind[/schema]/name</c>.
/// </summary>
internal sealed class OdbcMetadataProvider(OdbcProvider provider) : RelationalMetadataProvider(provider)
{
    private sealed record Relation(string? Schema, string Name, bool IsView);

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken)
    {
        if (parent is { Kind: DatabaseObjectKind.Table or DatabaseObjectKind.View })
        {
            return await LoadColumnsAsync(connection, parent, cancellationToken).ConfigureAwait(false);
        }

        var relations = await LoadRelationsAsync(connection, cancellationToken).ConfigureAwait(false);
        if (parent is null)
        {
            var schemas = relations.Select(r => r.Schema).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList();
            if (schemas.Count > 0)
            {
                return schemas.Select(s => Node(RelationalObjectId.Create(DatabaseObjectKind.Schema, s), s, null, s))
                    .Concat(Nodes(relations.Where(r => r.Schema is null), null)).ToArray();
            }

            return Nodes(relations, null).ToArray();
        }

        return parent.Kind == DatabaseObjectKind.Schema
            ? Nodes(relations.Where(r => string.Equals(r.Schema, parent.Parts[0], StringComparison.Ordinal)), parent).ToArray()
            : Array.Empty<DatabaseObject>();
    }

    protected override Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<DatabaseObject>>.Success([]));

    protected override bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) => false;

    protected override Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId id, CancellationToken cancellationToken) =>
        Task.FromResult<Result<string>>(Provider.ScriptUnsupported(id.Kind.ToString()));

    private static IEnumerable<DatabaseObject> Nodes(IEnumerable<Relation> relations, RelationalObjectId? parent) =>
        relations.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(r =>
        {
            var kind = r.IsView ? DatabaseObjectKind.View : DatabaseObjectKind.Table;
            var id = r.Schema is null ? RelationalObjectId.Create(kind, r.Name) : RelationalObjectId.Create(kind, r.Schema, r.Name);
            return Node(id, r.Name, parent, r.Schema);
        });

    private static async Task<List<Relation>> LoadRelationsAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        var relations = new List<Relation>();
        foreach (var (collection, view) in ((string, bool)[])[("Tables", false), ("Views", true)])
        {
            using var table = await connection.GetSchemaAsync(collection, cancellationToken).ConfigureAwait(false);
            foreach (DataRow row in table.Rows)
            {
                var name = Text(row, "TABLE_NAME");
                var type = Text(row, "TABLE_TYPE") ?? (view ? "VIEW" : "TABLE");
                var isView = type.Contains("VIEW", StringComparison.OrdinalIgnoreCase);
                if (name is null || type.Contains("SYSTEM", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var schema = Text(row, "TABLE_SCHEM");
                if (schema is not null && (schema.Equals("sys", StringComparison.OrdinalIgnoreCase)
                    || schema.Equals("information_schema", StringComparison.OrdinalIgnoreCase)
                    || schema.Equals("pg_catalog", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (!relations.Any(r => r.Name == name && r.Schema == schema))
                {
                    relations.Add(new Relation(schema, name, isView));
                }
            }
        }

        return relations;
    }

    private static async Task<Result<IReadOnlyList<DatabaseObject>>> LoadColumnsAsync(
        DbConnection connection, RelationalObjectId relation, CancellationToken cancellationToken)
    {
        var schema = relation.Parts.Count == 2 ? relation.Parts[0] : null;
        var name = relation.Parts[^1];

        // The restrictions of GetSchema are patterns: "_" and "%" match more than the name, so the rows are checked again.
        using var table = await connection.GetSchemaAsync("Columns", [null, schema, name, null], cancellationToken).ConfigureAwait(false);
        return table.Rows.Cast<DataRow>()
            .Where(r => Text(r, "TABLE_NAME") == name && (schema is null || Text(r, "TABLE_SCHEM") == schema))
            .OrderBy(r => int.TryParse(Text(r, "ORDINAL_POSITION"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(r => Text(r, "COLUMN_NAME") is not null)
            .Select(r =>
            {
                var column = Text(r, "COLUMN_NAME")!;
                return Node(
                    RelationalObjectId.Create(DatabaseObjectKind.Column, [.. relation.Parts, column]), column, relation, schema,
                    Text(r, "TYPE_NAME"), Text(r, "NULLABLE") switch { "0" => false, "1" => true, _ => null });
            })
            .ToArray();
    }

    private static string? Text(DataRow row, string column) =>
        row.Table.Columns.Contains(column) && row[column] is { } value and not DBNull
            && Convert.ToString(value, CultureInfo.InvariantCulture) is { Length: > 0 } text
            ? text
            : null;
}
