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
        SELECT COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_KEY FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name ORDER BY ORDINAL_POSITION
        """;

    // Smallest unique index without prefixes or functional parts whose columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT s.COLUMN_NAME FROM information_schema.STATISTICS s
        WHERE s.TABLE_SCHEMA = @schema AND s.TABLE_NAME = @name AND s.INDEX_NAME = (
            SELECT t.INDEX_NAME FROM (
                SELECT x.INDEX_NAME, COUNT(*) AS PART_COUNT FROM information_schema.STATISTICS x
                LEFT JOIN information_schema.COLUMNS cc ON cc.TABLE_SCHEMA = x.TABLE_SCHEMA AND cc.TABLE_NAME = x.TABLE_NAME AND cc.COLUMN_NAME = x.COLUMN_NAME
                WHERE x.TABLE_SCHEMA = @schema AND x.TABLE_NAME = @name AND x.NON_UNIQUE = 0 AND x.INDEX_NAME <> 'PRIMARY'
                GROUP BY x.INDEX_NAME
                HAVING SUM(CASE WHEN cc.IS_NULLABLE IS NULL OR cc.IS_NULLABLE = 'YES' THEN 1 ELSE 0 END) = 0
                   AND SUM(CASE WHEN x.SUB_PART IS NOT NULL THEN 1 ELSE 0 END) = 0
            ) t ORDER BY t.PART_COUNT, t.INDEX_NAME LIMIT 1)
        ORDER BY s.SEQ_IN_INDEX
        """;

    private const string IndexesSql = """
        SELECT DISTINCT INDEX_NAME FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name ORDER BY INDEX_NAME
        """;

    private const string ConstraintsSql = """
        SELECT CONSTRAINT_NAME FROM information_schema.TABLE_CONSTRAINTS
        WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @name ORDER BY CONSTRAINT_NAME
        """;

    private const string TriggersSql = """
        SELECT TRIGGER_NAME FROM information_schema.TRIGGERS
        WHERE EVENT_OBJECT_SCHEMA = @schema AND EVENT_OBJECT_TABLE = @name ORDER BY TRIGGER_NAME
        """;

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
            ? new HashSet<string>(await QueryAsync(connection, transaction, RowKeySql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false), StringComparer.Ordinal)
            : [];
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, s, t, c.Name), c.Name, parent, s, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));
        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        foreach (var (sql, kind) in new[] { (IndexesSql, DatabaseObjectKind.Index), (ConstraintsSql, DatabaseObjectKind.Constraint), (TriggersSql, DatabaseObjectKind.Trigger) })
        {
            var names = await QueryAsync(connection, transaction, sql, r => Text(r, 0)!, cancellationToken, args).ConfigureAwait(false);
            items.AddRange(names.Select(n => Node(RelationalObjectId.Create(kind, s, t, n), n, parent, s)));
        }

        return items;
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
