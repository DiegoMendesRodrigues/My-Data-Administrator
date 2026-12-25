using System.Data.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using static MyDataAdministrator.Connectors.Relational.SqlIdentifier;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Metadata from DuckDB's catalog functions: attached databases, schemas, tables, views, sequences
/// and macros, then columns, indexes and constraints. Create scripts come from the catalog's
/// <c>sql</c> columns. Object IDs: <c>kind/database[/schema[/table]]/name</c>.
/// </summary>
internal sealed class DuckDbMetadataProvider(DuckDbProvider provider) : RelationalMetadataProvider(provider)
{
    private const string DatabasesSql = "SELECT database_name FROM duckdb_databases() WHERE NOT internal ORDER BY database_name";

    // DuckDB marks "main" as internal; user databases hold no system schemas.
    private const string SchemasSql = """
        SELECT schema_name FROM duckdb_schemas() WHERE database_name = $db ORDER BY schema_name
        """;

    private const string ObjectsSql = """
        SELECT table_name, 'table' FROM duckdb_tables() WHERE database_name = $db AND schema_name = $schema
        UNION ALL
        SELECT view_name, 'view' FROM duckdb_views() WHERE database_name = $db AND schema_name = $schema AND NOT internal
        UNION ALL
        SELECT sequence_name, 'sequence' FROM duckdb_sequences() WHERE database_name = $db AND schema_name = $schema
        UNION ALL
        SELECT DISTINCT function_name, 'macro' FROM duckdb_functions()
        WHERE database_name = $db AND schema_name = $schema AND NOT internal AND function_type IN ('macro', 'table_macro')
        """;

    private const string ColumnsSql = """
        SELECT c.column_name, c.data_type, c.is_nullable,
               list_contains(coalesce((SELECT first(k.constraint_column_names) FROM duckdb_constraints() k
                   WHERE k.database_name = c.database_name AND k.schema_name = c.schema_name AND k.table_name = c.table_name
                     AND k.constraint_type = 'PRIMARY KEY'), []), c.column_name)
        FROM duckdb_columns() c
        WHERE c.database_name = $db AND c.schema_name = $schema AND c.table_name = $name
        ORDER BY c.column_index
        """;

    // UNIQUE constraints and unique indexes of the table with their columns, in creation order; the caller picks the smallest NOT NULL one.
    private const string RowKeySql = """
        SELECT constraint_name, constraint_column_names FROM duckdb_constraints()
        WHERE database_name = $db AND schema_name = $schema AND table_name = $name AND constraint_type = 'UNIQUE'
        ORDER BY constraint_name
        """;

    private const string UniqueIndexesSql = """
        SELECT CAST(expressions AS VARCHAR) FROM duckdb_indexes()
        WHERE database_name = $db AND schema_name = $schema AND table_name = $name AND is_unique
        ORDER BY index_name
        """;

    private const string IndexesSql = """
        SELECT index_name FROM duckdb_indexes() WHERE database_name = $db AND schema_name = $schema AND table_name = $name ORDER BY index_name
        """;

    private const string SchemaIndexesSql = """
        SELECT index_name, table_name FROM duckdb_indexes() WHERE database_name = $db AND schema_name = $schema ORDER BY index_name, table_name
        """;

    private const string TypesSql = """
        SELECT DISTINCT type_name FROM duckdb_types()
        WHERE database_name = $db AND schema_name = $schema AND NOT internal
        ORDER BY type_name
        """;

    private const string ForeignKeysSql = "SELECT DISTINCT constraint_name FROM duckdb_constraints() WHERE database_name = $db AND schema_name = $schema AND table_name = $name AND constraint_type = 'FOREIGN KEY'";

    private const string ConstraintsSql = """
        SELECT DISTINCT constraint_name FROM duckdb_constraints()
        WHERE database_name = $db AND schema_name = $schema AND table_name = $name AND constraint_type <> 'NOT NULL'
        ORDER BY constraint_name
        """;

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken)
    {
        if (parent is null)
        {
            var databases = await QueryAsync(connection, transaction, DatabasesSql, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
            return databases.Select(d => Node(RelationalObjectId.Create(DatabaseObjectKind.Catalog, d), d, null, null)).ToArray();
        }

        var parts = parent.Parts;
        switch (parent.Kind, parts.Count)
        {
            case (DatabaseObjectKind.Catalog, 1):
                var schemas = await QueryAsync(
                    connection, transaction, SchemasSql, r => r.GetString(0), cancellationToken, ("db", parts[0])).ConfigureAwait(false);
                return schemas.Select(s => Node(RelationalObjectId.Create(DatabaseObjectKind.Schema, parts[0], s), s, parent, s)).ToArray();

            case (DatabaseObjectKind.Schema, 2):
                var objects = await QueryAsync(
                    connection, transaction, ObjectsSql, r => (Name: r.GetString(0), Kind: r.GetString(1)), cancellationToken,
                    ("db", parts[0]), ("schema", parts[1])).ConfigureAwait(false);
                return objects
                    .Select(o => (o.Name, Kind: o.Kind switch
                    {
                        "table" => DatabaseObjectKind.Table,
                        "view" => DatabaseObjectKind.View,
                        "sequence" => DatabaseObjectKind.Sequence,
                        _ => DatabaseObjectKind.Function,
                    }))
                    .OrderBy(o => KindOrder(o.Kind)).ThenBy(o => o.Name, StringComparer.Ordinal)
                    .Select(o => Node(RelationalObjectId.Create(o.Kind, parts[0], parts[1], o.Name), o.Name, parent, parts[1]))
                    .ToArray();

            case (DatabaseObjectKind.Table or DatabaseObjectKind.View, 3):
                (string, object?)[] args = [("db", parts[0]), ("schema", parts[1]), ("name", parts[2])];
                var items = new List<DatabaseObject>();
                var columns = await QueryAsync(
                    connection, transaction, ColumnsSql,
                    r => (Name: r.GetString(0), Type: r.GetString(1), Nullable: r.GetBoolean(2), Pk: !r.IsDBNull(3) && r.GetBoolean(3)),
                    cancellationToken, args).ConfigureAwait(false);
                var rowKey = new HashSet<string>(StringComparer.Ordinal);
                if (parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk))
                {
                    var notNull = columns.Where(c => !c.Nullable).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
                    var unique = (await QueryAsync(
                        connection, transaction, RowKeySql, r => r.IsDBNull(1) ? [] : ((System.Collections.IEnumerable)r.GetValue(1)).Cast<object>().Select(o => o.ToString() ?? string.Empty).ToArray(),
                        cancellationToken, args).ConfigureAwait(false)).ToList();
                    var indexes = await QueryAsync(
                        connection, transaction, UniqueIndexesSql,
                        r => r.IsDBNull(0)
                            ? []
                            : r.GetString(0).Trim('[', ']').Split(',', StringSplitOptions.TrimEntries).Select(n => n.Trim('\'', '"')).ToArray(),
                        cancellationToken, args).ConfigureAwait(false);
                    unique.AddRange(indexes);
                    var best = unique.Where(u => u.Length > 0 && u.All(notNull.Contains)).OrderBy(u => u.Length).FirstOrDefault();
                    rowKey.UnionWith(best ?? []);
                }

                items.AddRange(columns.Select(c => Node(
                    RelationalObjectId.Create(DatabaseObjectKind.Column, parts[0], parts[1], parts[2], c.Name), c.Name, parent, parts[1], c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));
                if (parent.Kind == DatabaseObjectKind.Table)
                {
                    var tableIndexes = await QueryAsync(connection, transaction, IndexesSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
                    items.AddRange(tableIndexes.Select(n => IndexNode(parent, n, parts[1])));
                    var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
                    items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, parts[0], parts[1], parts[2], n), n, parent, parts[1])));

                    MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false));
                }

                return items;

            default:
                return Array.Empty<DatabaseObject>();
        }
    }

    // A schema of DuckDB is inside a database: kind/database/schema.
    protected override bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType && container is { Kind: DatabaseObjectKind.Schema, Parts.Count: 2 };

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadFolderAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, DatabaseObjectKind kind, CancellationToken cancellationToken)
    {
        if (kind == DatabaseObjectKind.Index)
        {
            return await LoadIndexesAsync(connection, transaction, container, cancellationToken).ConfigureAwait(false);
        }

        var (database, schema) = (container!.Parts[0], container.Parts[1]);
        var names = await QueryAsync(
            connection, transaction, TypesSql, r => r.GetString(0), cancellationToken, ("db", database), ("schema", schema)).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, database, schema, n), n, container, schema)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var (database, schema) = (container!.Parts[0], container.Parts[1]);
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql, r => (Name: r.GetString(0), Table: r.GetString(1)),
            cancellationToken, ("db", database), ("schema", schema)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(RelationalObjectId.Create(DatabaseObjectKind.Table, database, schema, i.Table), i.Name, schema)).ToArray();
    }

    protected override async Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken)
    {
        var parts = id.Parts;
        if (id.Kind is DatabaseObjectKind.Column or DatabaseObjectKind.Constraint or DatabaseObjectKind.Server)
        {
            return Provider.ScriptUnsupported(id.Kind.ToString());
        }

        // Only enums can be written back from the catalog.
        if (id.Kind == DatabaseObjectKind.DataType && parts.Count == 3)
        {
            var labels = await ScalarAsync(
                connection, transaction,
                """
                SELECT array_to_string(list_transform(labels, lambda x : '''' || replace(x, '''', '''''') || ''''), ', ')
                FROM duckdb_types() WHERE database_name = $db AND schema_name = $schema AND type_name = $name AND NOT internal
                  AND logical_type = 'ENUM' AND labels IS NOT NULL
                """,
                cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("name", parts[2])).ConfigureAwait(false);
            return labels is null
                ? Provider.ScriptUnsupported("data type")
                : $"CREATE TYPE {DoubleQuoted(parts[1])}.{DoubleQuoted(parts[2])} AS ENUM ({labels});";
        }

        string? script = (id.Kind, parts.Count) switch
        {
            (DatabaseObjectKind.Catalog, 1) => await ScalarAsync(
                connection, transaction,
                "SELECT path FROM duckdb_databases() WHERE database_name = $db AND path IS NOT NULL AND path <> ''",
                cancellationToken, ("db", parts[0])).ConfigureAwait(false) is { } path
                    ? $"ATTACH '{path.Replace("'", "''", StringComparison.Ordinal)}' AS {DoubleQuoted(parts[0])}"
                    : null,
            (DatabaseObjectKind.Schema, 2) => await ScalarAsync(
                connection, transaction,
                "SELECT 'CREATE SCHEMA ' || $quoted FROM duckdb_schemas() WHERE database_name = $db AND schema_name = $schema",
                cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("quoted", DoubleQuoted(parts[1]))).ConfigureAwait(false),
            (DatabaseObjectKind.Table, 3) => await CatalogSqlAsync(connection, transaction, "duckdb_tables()", "table_name", parts, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.View, 3) => await CatalogSqlAsync(connection, transaction, "duckdb_views()", "view_name", parts, cancellationToken).ConfigureAwait(false),
            // The stored statement of a sequence is not schema-qualified: rebuild it.
            (DatabaseObjectKind.Sequence, 3) => await ScalarAsync(
                connection, transaction,
                """
                SELECT 'CREATE SEQUENCE ' || $quoted || ' INCREMENT BY ' || increment_by || ' MINVALUE ' || min_value
                    || ' MAXVALUE ' || max_value || ' START WITH ' || start_value || CASE WHEN cycle THEN ' CYCLE' ELSE '' END
                FROM duckdb_sequences() WHERE database_name = $db AND schema_name = $schema AND sequence_name = $name
                """,
                cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("name", parts[2]),
                ("quoted", $"{DoubleQuoted(parts[1])}.{DoubleQuoted(parts[2])}")).ConfigureAwait(false),
            (DatabaseObjectKind.Function, 3) => await MacroAsync(connection, transaction, parts, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Index, 4) => await ScalarAsync(
                connection, transaction,
                "SELECT sql FROM duckdb_indexes() WHERE database_name = $db AND schema_name = $schema AND table_name = $table AND index_name = $name",
                cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("table", parts[2]), ("name", parts[3])).ConfigureAwait(false),
            _ => null,
        };

        return string.IsNullOrWhiteSpace(script) ? Provider.ObjectNotFound : script.TrimEnd().TrimEnd(';') + ";";
    }

    private static int KindOrder(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Table => 0,
        DatabaseObjectKind.View => 1,
        DatabaseObjectKind.Sequence => 2,
        _ => 3,
    };

    private async Task<string?> ScalarAsync(
        DbConnection connection, DbTransaction? transaction, string sql, CancellationToken cancellationToken, params (string, object?)[] args) =>
        (await QueryAsync(connection, transaction, sql, r => NullableString(r, 0), cancellationToken, args).ConfigureAwait(false)).FirstOrDefault();

    private Task<string?> CatalogSqlAsync(
        DbConnection connection, DbTransaction? transaction, string function, string nameColumn, IReadOnlyList<string> parts, CancellationToken cancellationToken) =>
        ScalarAsync(
            connection, transaction,
            $"SELECT sql FROM {function} WHERE database_name = $db AND schema_name = $schema AND {nameColumn} = $name",
            cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("name", parts[2]));

    /// <summary>Macros have no stored statement: it is rebuilt from the parameters and the definition.</summary>
    private async Task<string?> MacroAsync(DbConnection connection, DbTransaction? transaction, IReadOnlyList<string> parts, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction,
            """
            SELECT function_type, array_to_string(parameters, ', '), macro_definition FROM duckdb_functions()
            WHERE database_name = $db AND schema_name = $schema AND function_name = $name AND NOT internal
              AND function_type IN ('macro', 'table_macro')
            """,
            r => (Type: r.GetString(0), Parameters: NullableString(r, 1) ?? string.Empty, Definition: NullableString(r, 2)),
            cancellationToken, ("db", parts[0]), ("schema", parts[1]), ("name", parts[2])).ConfigureAwait(false);
        if (rows.Count == 0 || rows.Any(r => r.Definition is null))
        {
            return null;
        }

        var name = $"{DoubleQuoted(parts[1])}.{DoubleQuoted(parts[2])}";
        var overloads = rows.Select(r => $"({r.Parameters}) AS {(r.Type == "table_macro" ? "TABLE " : string.Empty)}{r.Definition}");
        return $"CREATE MACRO {name} {string.Join(", ", overloads)}";
    }
}
