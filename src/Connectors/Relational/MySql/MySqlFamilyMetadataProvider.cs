using System.Data.Common;
using System.Text;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using static MyDataAdministrator.Connectors.Relational.SqlIdentifier;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>
/// Metadata from information_schema: databases (shown as schemas), then tables, views, sequences
/// (MariaDB), procedures and functions, then columns, indexes, constraints and triggers. Create
/// scripts come from the server's SHOW CREATE statements. Object IDs: <c>kind/schema[/table]/name</c>.
/// </summary>
internal sealed class MySqlFamilyMetadataProvider(MySqlFamilyProvider provider) : RelationalMetadataProvider(provider)
{
    private const string SchemasSql = """
        SELECT SCHEMA_NAME FROM information_schema.SCHEMATA
        WHERE SCHEMA_NAME NOT IN ('information_schema', 'mysql', 'performance_schema', 'sys')
        ORDER BY SCHEMA_NAME
        """;

    private const string TablesSql = """
        SELECT TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = @schema ORDER BY TABLE_NAME
        """;

    private const string RoutinesSql = """
        SELECT ROUTINE_NAME, ROUTINE_TYPE FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = @schema ORDER BY ROUTINE_NAME
        """;

    private const string ColumnsSql = """
        -- COLUMN_KEY shows PRI for the first unique NOT NULL index of a table without primary key, so the real key comes from STATISTICS.
        SELECT c.COLUMN_NAME, c.COLUMN_TYPE, c.IS_NULLABLE,
               (SELECT 'PRI' FROM information_schema.STATISTICS p
                WHERE p.TABLE_SCHEMA = c.TABLE_SCHEMA AND p.TABLE_NAME = c.TABLE_NAME AND p.COLUMN_NAME = c.COLUMN_NAME AND p.INDEX_NAME = 'PRIMARY' LIMIT 1)
        FROM information_schema.COLUMNS c
        WHERE c.TABLE_SCHEMA = @schema AND c.TABLE_NAME = @name ORDER BY c.ORDINAL_POSITION
        """;

    // Smallest unique index without prefixes or functional parts whose columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT s.INDEX_NAME, s.COLUMN_NAME, COALESCE(c.IS_NULLABLE, 'YES'), CASE WHEN s.SUB_PART IS NULL THEN 0 ELSE 1 END
        FROM information_schema.STATISTICS s
        LEFT JOIN information_schema.COLUMNS c ON c.TABLE_SCHEMA = s.TABLE_SCHEMA AND c.TABLE_NAME = s.TABLE_NAME AND c.COLUMN_NAME = s.COLUMN_NAME
        WHERE s.TABLE_SCHEMA = @schema AND s.TABLE_NAME = @name AND s.NON_UNIQUE = 0 AND s.INDEX_NAME <> 'PRIMARY'
        ORDER BY s.INDEX_NAME, s.SEQ_IN_INDEX
        """;

    /// <summary>The unique index whose columns are all NOT NULL and whole (no prefix), with the fewest columns, then the smallest name (ADR-MDA-021).</summary>
    private static HashSet<string> ChooseRowKey(IReadOnlyList<(string Index, string Column, bool Nullable, bool Prefix)> parts) =>
        new(
            parts.GroupBy(p => p.Index, StringComparer.Ordinal)
                .Where(g => g.All(p => !p.Nullable && !p.Prefix))
                .OrderBy(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .FirstOrDefault()?.Select(p => p.Column) ?? [],
            StringComparer.Ordinal);

    private const string IndexesSql = """
        SELECT DISTINCT INDEX_NAME FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name ORDER BY INDEX_NAME
        """;

    private const string SchemaIndexesSql = """
        SELECT DISTINCT INDEX_NAME, TABLE_NAME FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = @schema ORDER BY INDEX_NAME, TABLE_NAME
        """;

    private const string ForeignKeysSql = "SELECT CONSTRAINT_NAME FROM information_schema.TABLE_CONSTRAINTS WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name AND CONSTRAINT_TYPE = 'FOREIGN KEY'";

    private const string ConstraintsSql = """
        SELECT CONSTRAINT_NAME FROM information_schema.TABLE_CONSTRAINTS
        WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name ORDER BY CONSTRAINT_NAME
        """;

    private const string TriggersSql = """
        SELECT TRIGGER_NAME FROM information_schema.TRIGGERS
        WHERE EVENT_OBJECT_SCHEMA = @schema AND EVENT_OBJECT_TABLE = @name ORDER BY TRIGGER_NAME
        """;

    private const string SchemaTriggersSql = """
        SELECT TRIGGER_NAME, EVENT_OBJECT_TABLE FROM information_schema.TRIGGERS
        WHERE EVENT_OBJECT_SCHEMA = @schema ORDER BY TRIGGER_NAME, EVENT_OBJECT_TABLE
        """;

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var triggers = await QueryAsync(
            connection, transaction, SchemaTriggersSql, r => (Name: Text(r, 0)!, Table: Text(r, 1)!), cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return triggers.Select(t => TriggerNode(RelationalObjectId.Create(DatabaseObjectKind.Table, schema, t.Table), t.Name, schema)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken)
    {
        if (parent is null)
        {
            var schemas = await QueryAsync(connection, transaction, SchemasSql, r => Text(r, 0)!, cancellationToken).ConfigureAwait(false);
            return schemas.Select(s => Node(RelationalObjectId.Create(DatabaseObjectKind.Schema, s), s, null, s)).ToArray();
        }

        if (parent.Kind == DatabaseObjectKind.Schema && parent.Parts.Count == 1)
        {
            var schema = parent.Parts[0];
            var tables = await QueryAsync(
                connection, transaction, TablesSql, r => (Name: Text(r, 0)!, Type: Text(r, 1)), cancellationToken, ("schema", schema)).ConfigureAwait(false);
            var routines = await QueryAsync(
                connection, transaction, RoutinesSql, r => (Name: Text(r, 0)!, Type: Text(r, 1)), cancellationToken, ("schema", schema)).ConfigureAwait(false);
            return tables
                .Select(t => (t.Name, Kind: t.Type switch
                {
                    "VIEW" or "SYSTEM VIEW" => DatabaseObjectKind.View,
                    "SEQUENCE" => DatabaseObjectKind.Sequence,
                    _ => DatabaseObjectKind.Table,
                }))
                .Concat(routines.Select(r => (r.Name, Kind: r.Type == "PROCEDURE" ? DatabaseObjectKind.Procedure : DatabaseObjectKind.Function)))
                .OrderBy(o => KindOrder(o.Kind)).ThenBy(o => o.Name, StringComparer.Ordinal)
                .Select(o => Node(RelationalObjectId.Create(o.Kind, schema, o.Name), o.Name, parent, schema))
                .ToArray();
        }

        if (parent.Kind is not (DatabaseObjectKind.Table or DatabaseObjectKind.View) || parent.Parts.Count != 2)
        {
            return Array.Empty<DatabaseObject>();
        }

        var (s, t) = (parent.Parts[0], parent.Parts[1]);
        (string, object?)[] args = [("schema", s), ("name", t)];
        var items = new List<DatabaseObject>();
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: Text(r, 0)!, Type: Text(r, 1), Nullable: Text(r, 2) == "YES", Pk: Text(r, 3) == "PRI"),
            cancellationToken, args).ConfigureAwait(false);
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk)
            ? ChooseRowKey(await QueryAsync(connection, transaction, RowKeySql, r => (Index: Text(r, 0)!, Column: Text(r, 1)!, Nullable: Text(r, 2) != "NO", Prefix: Text(r, 3) != "0"), cancellationToken, args).ConfigureAwait(false))
            : [];
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, s, t, c.Name), c.Name, parent, s, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));
        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        var indexes = await QueryAsync(connection, transaction, IndexesSql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false);
        items.AddRange(indexes.Select(n => IndexNode(parent, n, s)));
        var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false);
        items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, s, t, n), n, parent, s)));
        var triggers = await QueryAsync(connection, transaction, TriggersSql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false);
        items.AddRange(triggers.Select(n => TriggerNode(parent, n, s)));

        MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false));
        return items;
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql, r => (Name: Text(r, 0)!, Table: Text(r, 1)!), cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(RelationalObjectId.Create(DatabaseObjectKind.Table, schema, i.Table), i.Name, schema)).ToArray();
    }

    protected override async Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken)
    {
        var parts = id.Parts;
        if (id.Kind is DatabaseObjectKind.Column or DatabaseObjectKind.Catalog or DatabaseObjectKind.Server)
        {
            return Provider.ScriptUnsupported(id.Kind.ToString());
        }

        if (!await ExistsAsync(connection, transaction, id, cancellationToken).ConfigureAwait(false))
        {
            return Provider.ObjectNotFound;
        }

        // SHOW statements take no parameters; every identifier is quoted.
        var qualified = parts.Count >= 2 ? $"{Backticked(parts[0])}.{Backticked(parts[1])}" : Backticked(parts[0]);
        string? script = (id.Kind, parts.Count) switch
        {
            (DatabaseObjectKind.Schema, 1) => await ShowAsync(connection, transaction, $"SHOW CREATE DATABASE {qualified}", 1, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Table, 2) => await ShowAsync(connection, transaction, $"SHOW CREATE TABLE {qualified}", 1, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.View, 2) => await ShowAsync(connection, transaction, $"SHOW CREATE VIEW {qualified}", 1, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Sequence, 2) => await ShowAsync(connection, transaction, $"SHOW CREATE SEQUENCE {qualified}", 1, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Procedure, 2) => await ShowAsync(connection, transaction, $"SHOW CREATE PROCEDURE {qualified}", 2, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Function, 2) => await ShowAsync(connection, transaction, $"SHOW CREATE FUNCTION {qualified}", 2, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Trigger, 3) => await ShowAsync(
                connection, transaction, $"SHOW CREATE TRIGGER {Backticked(parts[0])}.{Backticked(parts[2])}", 2, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Index or DatabaseObjectKind.Constraint, 3) => await TableClauseAsync(
                connection, transaction, qualified, id.Kind, parts[2], cancellationToken).ConfigureAwait(false),
            _ => null,
        };

        return script is null ? Provider.ObjectNotFound : script.TrimEnd().TrimEnd(';') + ";";
    }

    /// <summary>Reads a text column that MySQL may return as binary from information_schema.</summary>
    private static string? Text(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal) switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            var value => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
        };

    private static int KindOrder(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Table => 0,
        DatabaseObjectKind.View => 1,
        DatabaseObjectKind.Sequence => 2,
        DatabaseObjectKind.Procedure => 3,
        _ => 4,
    };

    private async Task<bool> ExistsAsync(DbConnection connection, DbTransaction? transaction, RelationalObjectId id, CancellationToken cancellationToken)
    {
        var parts = id.Parts;
        var (sql, args) = (id.Kind, parts.Count) switch
        {
            (DatabaseObjectKind.Schema, 1) => ("SELECT 1 FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = @schema", new (string, object?)[] { ("schema", parts[0]) }),
            (DatabaseObjectKind.Procedure or DatabaseObjectKind.Function, 2) => (
                "SELECT 1 FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = @schema AND ROUTINE_NAME = @name",
                [("schema", parts[0]), ("name", parts[1])]),
            (DatabaseObjectKind.Trigger, 3) => (
                "SELECT 1 FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = @schema AND TRIGGER_NAME = @name",
                [("schema", parts[0]), ("name", parts[2])]),
            (_, >= 2) => (
                "SELECT 1 FROM information_schema.TABLES WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name",
                [("schema", parts[0]), ("name", parts[1])]),
            _ => ((string?)null, Array.Empty<(string, object?)>()),
        };
        return sql is not null && (await QueryAsync(connection, transaction, sql, _ => true, cancellationToken, args).ConfigureAwait(false)).Count > 0;
    }

    private async Task<string?> ShowAsync(DbConnection connection, DbTransaction? transaction, string sql, int ordinal, CancellationToken cancellationToken) =>
        (await QueryAsync(connection, transaction, sql, r => Text(r, ordinal), cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    /// <summary>The index or constraint line of SHOW CREATE TABLE, as an ALTER TABLE statement.</summary>
    private async Task<string?> TableClauseAsync(
        DbConnection connection, DbTransaction? transaction, string table, DatabaseObjectKind kind, string name, CancellationToken cancellationToken)
    {
        var create = await ShowAsync(connection, transaction, $"SHOW CREATE TABLE {table}", 1, cancellationToken).ConfigureAwait(false);
        if (create is null)
        {
            return null;
        }

        var quoted = Backticked(name);
        foreach (var raw in create.Split('\n'))
        {
            var line = raw.Trim().TrimEnd(',');
            var matches = name == "PRIMARY"
                ? line.StartsWith("PRIMARY KEY", StringComparison.Ordinal)
                : kind == DatabaseObjectKind.Index
                    ? line.Contains($"KEY {quoted}", StringComparison.Ordinal) || line.Contains($"INDEX {quoted}", StringComparison.Ordinal)
                    : line.StartsWith($"CONSTRAINT {quoted}", StringComparison.Ordinal) || line.StartsWith($"UNIQUE KEY {quoted}", StringComparison.Ordinal);
            if (matches)
            {
                return $"ALTER TABLE {table} ADD {line}";
            }
        }

        return null;
    }
}
