using System.Data.Common;
using System.Globalization;
using System.Text;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using static MyDataAdministrator.Connectors.Relational.SqlIdentifier;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>
/// Metadata from the <c>RDB$</c> system tables. A Firebird database has no schemas, so the roots are the objects
/// themselves: tables, views, sequences, procedures, functions and packages (with no children), then columns, indexes, constraints and triggers.
/// Object IDs: <c>kind/name</c> and <c>kind/table/name</c>.
/// </summary>
internal sealed class FirebirdMetadataProvider(FirebirdProvider provider) : RelationalMetadataProvider(provider)
{
    private const string Tables = "SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$VIEW_BLR IS NULL ORDER BY 1";

    private const string Views = "SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$VIEW_BLR IS NOT NULL ORDER BY 1";

    private const string Sequences = "SELECT TRIM(RDB$GENERATOR_NAME) FROM RDB$GENERATORS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 ORDER BY 1";

    private const string Procedures = "SELECT TRIM(RDB$PROCEDURE_NAME) FROM RDB$PROCEDURES WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$PACKAGE_NAME IS NULL ORDER BY 1";

    private const string Functions = "SELECT TRIM(RDB$FUNCTION_NAME) FROM RDB$FUNCTIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$PACKAGE_NAME IS NULL ORDER BY 1";

    // System packages (RDB$TIME_ZONE_UTIL, RDB$PROFILER...) are left out. Needs Firebird 3 or later.
    private const string PackagesSql = "SELECT TRIM(RDB$PACKAGE_NAME) FROM RDB$PACKAGES WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 ORDER BY 1";

    private const string ExternalTablesSql = "SELECT TRIM(RDB$RELATION_NAME) FROM RDB$RELATIONS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$EXTERNAL_FILE IS NOT NULL";

    // Domains someone created: the ones made for columns are named RDB$n and are not flagged as system.
    private const string DomainsSql = "SELECT TRIM(RDB$FIELD_NAME) FROM RDB$FIELDS WHERE COALESCE(RDB$SYSTEM_FLAG, 0) = 0 AND RDB$FIELD_NAME NOT STARTING WITH 'RDB$' ORDER BY 1";

    private const string DomainSql = """
        SELECT RDB$FIELD_TYPE, RDB$FIELD_SUB_TYPE, RDB$FIELD_PRECISION, RDB$FIELD_SCALE, RDB$FIELD_LENGTH, RDB$CHARACTER_LENGTH,
               COALESCE(RDB$NULL_FLAG, 0), RDB$DEFAULT_SOURCE, RDB$VALIDATION_SOURCE
        FROM RDB$FIELDS WHERE RDB$FIELD_NAME = @name
        """;

    internal const string ColumnsSql = """
        SELECT TRIM(rf.RDB$FIELD_NAME), f.RDB$FIELD_TYPE, f.RDB$FIELD_SUB_TYPE, f.RDB$FIELD_PRECISION, f.RDB$FIELD_SCALE,
               f.RDB$FIELD_LENGTH, f.RDB$CHARACTER_LENGTH,
               CASE WHEN COALESCE(rf.RDB$NULL_FLAG, f.RDB$NULL_FLAG, 0) = 1 THEN 0 ELSE 1 END,
               CASE WHEN EXISTS (
                   SELECT 1 FROM RDB$RELATION_CONSTRAINTS rc JOIN RDB$INDEX_SEGMENTS s ON s.RDB$INDEX_NAME = rc.RDB$INDEX_NAME
                   WHERE rc.RDB$RELATION_NAME = rf.RDB$RELATION_NAME AND rc.RDB$CONSTRAINT_TYPE = 'PRIMARY KEY' AND s.RDB$FIELD_NAME = rf.RDB$FIELD_NAME)
                    THEN 1 ELSE 0 END,
               COALESCE(rf.RDB$DEFAULT_SOURCE, f.RDB$DEFAULT_SOURCE), rf.RDB$IDENTITY_TYPE
        FROM RDB$RELATION_FIELDS rf JOIN RDB$FIELDS f ON f.RDB$FIELD_NAME = rf.RDB$FIELD_SOURCE
        WHERE rf.RDB$RELATION_NAME = @name ORDER BY rf.RDB$FIELD_POSITION
        """;

    // Smallest unique constraint whose columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT TRIM(s.RDB$FIELD_NAME) FROM RDB$INDEX_SEGMENTS s
        WHERE s.RDB$INDEX_NAME = (
            SELECT FIRST 1 rc.RDB$INDEX_NAME FROM RDB$RELATION_CONSTRAINTS rc
            WHERE rc.RDB$RELATION_NAME = @name AND rc.RDB$CONSTRAINT_TYPE = 'UNIQUE'
              AND NOT EXISTS (
                  SELECT 1 FROM RDB$INDEX_SEGMENTS x
                  JOIN RDB$RELATION_FIELDS xf ON xf.RDB$RELATION_NAME = rc.RDB$RELATION_NAME AND xf.RDB$FIELD_NAME = x.RDB$FIELD_NAME
                  JOIN RDB$FIELDS xd ON xd.RDB$FIELD_NAME = xf.RDB$FIELD_SOURCE
                  WHERE x.RDB$INDEX_NAME = rc.RDB$INDEX_NAME AND COALESCE(xf.RDB$NULL_FLAG, xd.RDB$NULL_FLAG, 0) <> 1)
            ORDER BY (SELECT COUNT(*) FROM RDB$INDEX_SEGMENTS y WHERE y.RDB$INDEX_NAME = rc.RDB$INDEX_NAME), rc.RDB$CONSTRAINT_NAME)
        """;

    private const string IndexesSql = """
        SELECT TRIM(i.RDB$INDEX_NAME) FROM RDB$INDICES i
        WHERE i.RDB$RELATION_NAME = @name AND COALESCE(i.RDB$SYSTEM_FLAG, 0) = 0
          AND NOT EXISTS (SELECT 1 FROM RDB$RELATION_CONSTRAINTS c WHERE c.RDB$INDEX_NAME = i.RDB$INDEX_NAME)
        ORDER BY 1
        """;

    private const string DatabaseIndexesSql = """
        SELECT TRIM(i.RDB$INDEX_NAME), TRIM(i.RDB$RELATION_NAME) FROM RDB$INDICES i
        JOIN RDB$RELATIONS r ON r.RDB$RELATION_NAME = i.RDB$RELATION_NAME
        WHERE COALESCE(i.RDB$SYSTEM_FLAG, 0) = 0 AND COALESCE(r.RDB$SYSTEM_FLAG, 0) = 0 AND r.RDB$VIEW_BLR IS NULL
          AND NOT EXISTS (SELECT 1 FROM RDB$RELATION_CONSTRAINTS c WHERE c.RDB$INDEX_NAME = i.RDB$INDEX_NAME)
        ORDER BY 1, 2
        """;

    private const string DatabaseTriggersSql = """
        SELECT TRIM(t.RDB$TRIGGER_NAME), TRIM(t.RDB$RELATION_NAME) FROM RDB$TRIGGERS t
        JOIN RDB$RELATIONS r ON r.RDB$RELATION_NAME = t.RDB$RELATION_NAME
        WHERE COALESCE(t.RDB$SYSTEM_FLAG, 0) = 0 AND COALESCE(r.RDB$SYSTEM_FLAG, 0) = 0 AND r.RDB$VIEW_BLR IS NULL
        ORDER BY 1, 2
        """;

    private const string ForeignKeysSql = "SELECT TRIM(RDB$CONSTRAINT_NAME) FROM RDB$RELATION_CONSTRAINTS WHERE RDB$RELATION_NAME = @name AND RDB$CONSTRAINT_TYPE = 'FOREIGN KEY'";

    private const string ConstraintsSql = """
        SELECT TRIM(RDB$CONSTRAINT_NAME) FROM RDB$RELATION_CONSTRAINTS
        WHERE RDB$RELATION_NAME = @name AND RDB$CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY', 'CHECK')
        ORDER BY CASE RDB$CONSTRAINT_TYPE WHEN 'PRIMARY KEY' THEN 0 WHEN 'UNIQUE' THEN 1 WHEN 'CHECK' THEN 2 ELSE 3 END, 1
        """;

    private const string TriggersSql = "SELECT TRIM(RDB$TRIGGER_NAME) FROM RDB$TRIGGERS WHERE RDB$RELATION_NAME = @name AND COALESCE(RDB$SYSTEM_FLAG, 0) = 0 ORDER BY 1";

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken)
    {
        if (parent is null)
        {
            var items = new List<DatabaseObject>();
            foreach (var (sql, kind) in new[]
            {
                (Tables, DatabaseObjectKind.Table), (Views, DatabaseObjectKind.View), (Sequences, DatabaseObjectKind.Sequence),
                (Procedures, DatabaseObjectKind.Procedure), (Functions, DatabaseObjectKind.Function),
            })
            {
                var names = await QueryAsync(connection, transaction, sql, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
                items.AddRange(names.Select(n => Node(RelationalObjectId.Create(kind, n), n, null, null)));
            }

            var external = (await QueryAsync(connection, transaction, ExternalTablesSql, r => r.GetString(0), cancellationToken).ConfigureAwait(false))
                .ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == DatabaseObjectKind.Table && external.Contains(items[i].Name))
                {
                    items[i] = Foreign(items[i]);
                }
            }

            return items;
        }

        return parent.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View && parent.Parts.Count == 1
            ? await LoadRelationAsync(connection, transaction, parent, cancellationToken).ConfigureAwait(false)
            : Array.Empty<DatabaseObject>();
    }

    // No schemas: the tables are at the root.
    protected override bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Package or DatabaseObjectKind.Trigger && container is null;

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadFolderAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, DatabaseObjectKind kind, CancellationToken cancellationToken)
    {
        if (kind == DatabaseObjectKind.Index)
        {
            return await LoadIndexesAsync(connection, transaction, container, cancellationToken).ConfigureAwait(false);
        }

        if (kind == DatabaseObjectKind.Trigger)
        {
            return await LoadTriggersAsync(connection, transaction, container, cancellationToken).ConfigureAwait(false);
        }

        var names = await QueryAsync(connection, transaction, kind == DatabaseObjectKind.Package ? PackagesSql : DomainsSql, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, n), n, null, null)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var indexes = await QueryAsync(
            connection, transaction, DatabaseIndexesSql, r => (Name: r.GetString(0), Table: r.GetString(1)), cancellationToken).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(RelationalObjectId.Create(DatabaseObjectKind.Table, i.Table), i.Name, null)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var triggers = await QueryAsync(
            connection, transaction, DatabaseTriggersSql, r => (Name: r.GetString(0), Table: r.GetString(1)), cancellationToken).ConfigureAwait(false);
        return triggers.Select(t => TriggerNode(RelationalObjectId.Create(DatabaseObjectKind.Table, t.Table), t.Name, null)).ToArray();
    }

    protected override async Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken)
    {
        var parts = id.Parts;

        // A CREATE TABLE without its EXTERNAL FILE would make another kind of table.
        if (id.Kind == DatabaseObjectKind.Table && parts.Count == 1
            && (await QueryAsync(connection, transaction, ExternalTablesSql, r => r.GetString(0), cancellationToken).ConfigureAwait(false)).Contains(parts[0]))
        {
            return Provider.ScriptUnsupported("external table");
        }

        if (id.Kind == DatabaseObjectKind.Package && parts.Count == 1)
        {
            return await PackageScriptAsync(connection, transaction, parts[0], cancellationToken).ConfigureAwait(false);
        }

        string? script = (id.Kind, parts.Count) switch
        {
            (DatabaseObjectKind.DataType, 1) => await DomainScriptAsync(connection, transaction, parts[0], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Table, 1) => await TableScriptAsync(connection, transaction, parts[0], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.View, 1) => await SourceAsync(
                connection, transaction, "SELECT RDB$VIEW_SOURCE FROM RDB$RELATIONS WHERE RDB$RELATION_NAME = @name", parts[0], cancellationToken).ConfigureAwait(false) is { } view
                ? $"CREATE VIEW {DoubleQuoted(parts[0])} AS\n{view.Trim().TrimEnd(';')};"
                : null,
            (DatabaseObjectKind.Sequence, 1) => await ExistsAsync(
                connection, transaction, "SELECT 1 FROM RDB$GENERATORS WHERE RDB$GENERATOR_NAME = @name", parts[0], cancellationToken).ConfigureAwait(false)
                ? $"CREATE SEQUENCE {DoubleQuoted(parts[0])};"
                : null,
            (DatabaseObjectKind.Procedure, 1) => await RoutineAsync(
                connection, transaction, "SELECT RDB$PROCEDURE_SOURCE FROM RDB$PROCEDURES WHERE RDB$PROCEDURE_NAME = @name", "PROCEDURE", parts[0], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Function, 1) => await RoutineAsync(
                connection, transaction, "SELECT RDB$FUNCTION_SOURCE FROM RDB$FUNCTIONS WHERE RDB$FUNCTION_NAME = @name", "FUNCTION", parts[0], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Trigger, 2) => await RoutineAsync(
                connection, transaction, "SELECT RDB$TRIGGER_SOURCE FROM RDB$TRIGGERS WHERE RDB$TRIGGER_NAME = @name", "TRIGGER", parts[1], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Index, 2) => await IndexScriptAsync(connection, transaction, parts[0], parts[1], cancellationToken).ConfigureAwait(false),
            _ => null,
        };

        return script is null ? Provider.ObjectNotFound : script;
    }

    /// <summary>The header and, when there is one, the body of a package, from the stored source.</summary>
    private async Task<Result<string>> PackageScriptAsync(
        DbConnection connection, DbTransaction? transaction, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction,
            "SELECT RDB$PACKAGE_HEADER_SOURCE, RDB$PACKAGE_BODY_SOURCE FROM RDB$PACKAGES WHERE RDB$PACKAGE_NAME = @name",
            r => (Header: Provider.ReadValue(r, 0)?.ToString(), Body: Provider.ReadValue(r, 1)?.ToString()),
            cancellationToken, ("name", name)).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return Provider.ObjectNotFound;
        }

        var (header, body) = rows[0];
        if (string.IsNullOrWhiteSpace(header))
        {
            return Provider.ScriptUnsupported("package without stored source");
        }

        var script = $"SET TERM ^ ;\nCREATE PACKAGE {DoubleQuoted(name)}\nAS\n{header.Trim()}\n^";
        if (!string.IsNullOrWhiteSpace(body))
        {
            script += $"\n\nCREATE PACKAGE BODY {DoubleQuoted(name)}\nAS\n{body.Trim()}\n^";
        }

        return script + "\nSET TERM ; ^";
    }

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadRelationAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var table = parent.Parts[0];
        (string, object?)[] args = [("name", table)];
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: r.GetString(0), Type: FirebirdTypes.Format(Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), Number(r, 2), Number(r, 3), Number(r, 4), Number(r, 5), Number(r, 6)),
                Nullable: Convert.ToInt32(r.GetValue(7), CultureInfo.InvariantCulture) == 1, Pk: Convert.ToInt32(r.GetValue(8), CultureInfo.InvariantCulture) == 1),
            cancellationToken, args).ConfigureAwait(false);
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk)
            ? new HashSet<string>(await QueryAsync(connection, transaction, RowKeySql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false), StringComparer.Ordinal)
            : [];
        var items = new List<DatabaseObject>();
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, table, c.Name), c.Name, parent, null, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));
        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        var indexes = await QueryAsync(connection, transaction, IndexesSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(indexes.Select(n => IndexNode(parent, n, null)));
        var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, table, n), n, parent, null)));
        var triggers = await QueryAsync(connection, transaction, TriggersSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(triggers.Select(n => TriggerNode(parent, n, null)));

        MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false));

        return items;
    }

    private async Task<string?> TableScriptAsync(DbConnection connection, DbTransaction? transaction, string table, CancellationToken cancellationToken)
    {
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: r.GetString(0), Type: FirebirdTypes.Format(Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), Number(r, 2), Number(r, 3), Number(r, 4), Number(r, 5), Number(r, 6)),
                Nullable: Convert.ToInt32(r.GetValue(7), CultureInfo.InvariantCulture) == 1,
                Default: FirebirdTypes.CleanDefault(NullableString(r, 9)), Identity: !r.IsDBNull(10)),
            cancellationToken, ("name", table)).ConfigureAwait(false);
        if (columns.Count == 0)
        {
            return null;
        }

        var keys = await QueryAsync(
            connection, transaction, """
                SELECT TRIM(rc.RDB$CONSTRAINT_NAME), TRIM(rc.RDB$CONSTRAINT_TYPE), TRIM(s.RDB$FIELD_NAME)
                FROM RDB$RELATION_CONSTRAINTS rc JOIN RDB$INDEX_SEGMENTS s ON s.RDB$INDEX_NAME = rc.RDB$INDEX_NAME
                WHERE rc.RDB$RELATION_NAME = @name AND rc.RDB$CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE')
                ORDER BY rc.RDB$CONSTRAINT_NAME, s.RDB$FIELD_POSITION
                """,
            r => (Name: r.GetString(0), Kind: r.GetString(1), Column: r.GetString(2)), cancellationToken, ("name", table)).ConfigureAwait(false);

        var lines = columns
            .Select(c => $"    {DoubleQuoted(c.Name)} {c.Type}{(c.Identity ? " GENERATED BY DEFAULT AS IDENTITY" : string.Empty)}{(c.Default is null || c.Identity ? string.Empty : " DEFAULT " + c.Default)}{(c.Nullable ? string.Empty : " NOT NULL")}")
            .Concat(keys.GroupBy(k => (k.Name, k.Kind)).Select(g => $"    CONSTRAINT {DoubleQuoted(g.Key.Name)} {g.Key.Kind} ({string.Join(", ", g.Select(k => DoubleQuoted(k.Column)))})"));
        return new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"CREATE TABLE {DoubleQuoted(table)} (\n")
            .AppendJoin(",\n", lines)
            .Append("\n);")
            .ToString();
    }

    private async Task<string?> DomainScriptAsync(DbConnection connection, DbTransaction? transaction, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, DomainSql,
            r => (Type: FirebirdTypes.Format(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), Number(r, 1), Number(r, 2), Number(r, 3), Number(r, 4), Number(r, 5)),
                Nullable: Convert.ToInt32(r.GetValue(6), CultureInfo.InvariantCulture) != 1,
                Default: FirebirdTypes.CleanDefault(NullableString(r, 7)), Check: NullableString(r, 8)),
            cancellationToken, ("name", name)).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return null;
        }

        var domain = rows[0];
        return $"CREATE DOMAIN {DoubleQuoted(name)} AS {domain.Type}{(domain.Default is null ? string.Empty : " DEFAULT " + domain.Default)}{(domain.Nullable ? string.Empty : " NOT NULL")}{(domain.Check is null ? string.Empty : " " + domain.Check.Trim())};";
    }

    private async Task<string?> IndexScriptAsync(
        DbConnection connection, DbTransaction? transaction, string table, string index, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, """
                SELECT COALESCE(i.RDB$UNIQUE_FLAG, 0), TRIM(s.RDB$FIELD_NAME) FROM RDB$INDICES i
                JOIN RDB$INDEX_SEGMENTS s ON s.RDB$INDEX_NAME = i.RDB$INDEX_NAME
                WHERE i.RDB$RELATION_NAME = @table AND i.RDB$INDEX_NAME = @name ORDER BY s.RDB$FIELD_POSITION
                """,
            r => (Unique: Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) == 1, Column: r.GetString(1)), cancellationToken,
            ("table", table), ("name", index)).ConfigureAwait(false);
        return rows.Count == 0
            ? null
            : $"CREATE {(rows[0].Unique ? "UNIQUE " : string.Empty)}INDEX {DoubleQuoted(index)} ON {DoubleQuoted(table)} ({string.Join(", ", rows.Select(r => DoubleQuoted(r.Column)))});";
    }

    /// <summary>The stored source of a trigger, procedure or function, with the terminator change a script needs.</summary>
    private async Task<string?> RoutineAsync(
        DbConnection connection, DbTransaction? transaction, string sql, string kind, string name, CancellationToken cancellationToken)
    {
        var source = await SourceAsync(connection, transaction, sql, name, cancellationToken).ConfigureAwait(false);
        return source is null
            ? null
            : $"-- {kind} {name}: the body as stored; the header (parameters, table, event) is not part of it.\nSET TERM ^ ;\n{source.Trim()}\n^\nSET TERM ; ^";
    }

    private async Task<string?> SourceAsync(DbConnection connection, DbTransaction? transaction, string sql, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(connection, transaction, sql, r => Provider.ReadValue(r, 0)?.ToString(), cancellationToken, ("name", name)).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    private async Task<bool> ExistsAsync(DbConnection connection, DbTransaction? transaction, string sql, string name, CancellationToken cancellationToken) =>
        (await QueryAsync(connection, transaction, sql, r => r.GetValue(0), cancellationToken, ("name", name)).ConfigureAwait(false)).Count > 0;

    private static int? Number(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
}
