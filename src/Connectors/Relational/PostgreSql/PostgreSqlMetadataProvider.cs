using System.Data.Common;
using System.Globalization;
using System.Text;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using static MyDataAdministrator.Connectors.Relational.SqlIdentifier;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>
/// Metadata from pg_catalog of the session's database: schemas, then tables, views, materialized
/// views, sequences (except those owned by identity or serial columns), functions and procedures,
/// then columns, indexes, constraints and triggers.
/// Object IDs: <c>kind/schema[/table]/name</c>; functions use their signature as name.
/// </summary>
internal sealed class PostgreSqlMetadataProvider(PostgreSqlProvider provider) : RelationalMetadataProvider(provider)
{
    private const string SchemasSql = """
        SELECT nspname FROM pg_catalog.pg_namespace
        WHERE nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
          AND nspname NOT LIKE 'pg\_temp\_%' AND nspname NOT LIKE 'pg\_toast\_temp\_%'
        ORDER BY nspname
        """;

    private const string RelationsSql = """
        SELECT c.relname, c.relkind::text FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relkind IN ('r', 'p', 'f', 'v', 'm', 'S')
          AND NOT (c.relkind = 'S' AND EXISTS (
              SELECT 1 FROM pg_catalog.pg_depend d
              WHERE d.classid = 'pg_catalog.pg_class'::regclass AND d.objid = c.oid AND d.deptype IN ('i', 'a')))
        ORDER BY c.relname
        """;

    private const string RoutinesSql = """
        SELECT p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')', p.prokind::text
        FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
        WHERE n.nspname = @schema AND p.prokind IN ('f', 'p')
        ORDER BY 1
        """;

    // Row types of tables, arrays and the multiranges that come with a range are not types someone created.
    private const string TypesSql = """
        SELECT t.typname FROM pg_catalog.pg_type t
        JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
        LEFT JOIN pg_catalog.pg_class c ON c.oid = t.typrelid
        WHERE n.nspname = @schema AND t.typtype IN ('b', 'c', 'd', 'e', 'r') AND t.typcategory <> 'A'
          AND (t.typtype <> 'c' OR c.relkind = 'c')
        ORDER BY t.typname
        """;

    private const string AggregatesSql = """
        SELECT p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')'
        FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
        WHERE n.nspname = @schema AND p.prokind = 'a'
        ORDER BY 1
        """;

    private const string TypeSql = """
        SELECT t.typtype::text, pg_catalog.format_type(t.typbasetype, t.typtypmod), t.typnotnull, t.typdefault
        FROM pg_catalog.pg_type t JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
        WHERE n.nspname = @schema AND t.typname = @name
        """;

    private const string DomainChecksSql = """
        SELECT co.conname, pg_catalog.pg_get_constraintdef(co.oid, true)
        FROM pg_catalog.pg_constraint co
        JOIN pg_catalog.pg_type t ON t.oid = co.contypid
        JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
        WHERE n.nspname = @schema AND t.typname = @name AND co.contype = 'c'
        ORDER BY co.conname
        """;

    private const string EnumLabelsSql = """
        SELECT e.enumlabel FROM pg_catalog.pg_enum e
        JOIN pg_catalog.pg_type t ON t.oid = e.enumtypid
        JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
        WHERE n.nspname = @schema AND t.typname = @name
        ORDER BY e.enumsortorder
        """;

    private const string CompositeFieldsSql = """
        SELECT a.attname, pg_catalog.format_type(a.atttypid, a.atttypmod)
        FROM pg_catalog.pg_type t
        JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
        JOIN pg_catalog.pg_attribute a ON a.attrelid = t.typrelid AND a.attnum > 0 AND NOT a.attisdropped
        WHERE n.nspname = @schema AND t.typname = @name
        ORDER BY a.attnum
        """;

    private const string RelationFilter = """
        FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relname = @name
        """;

    private const string ColumnsSql = """
        SELECT a.attname, pg_catalog.format_type(a.atttypid, a.atttypmod), NOT a.attnotnull,
               EXISTS (SELECT 1 FROM pg_catalog.pg_index i WHERE i.indrelid = c.oid AND i.indisprimary AND a.attnum = ANY (i.indkey::int2[])),
               pg_catalog.pg_get_expr(d.adbin, d.adrelid), a.attidentity::text, a.attgenerated::text
        FROM pg_catalog.pg_attribute a
        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
        WHERE n.nspname = @schema AND c.relname = @name AND a.attnum > 0 AND NOT a.attisdropped
        ORDER BY a.attnum
        """;

    // Smallest unique index without predicate, expressions or included columns whose columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT a.attname
        FROM pg_catalog.pg_index i
        JOIN pg_catalog.pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = ANY (i.indkey::int2[])
        WHERE i.indexrelid = (
            SELECT x.indexrelid FROM pg_catalog.pg_index x
            JOIN pg_catalog.pg_class xc ON xc.oid = x.indrelid
            JOIN pg_catalog.pg_namespace xn ON xn.oid = xc.relnamespace
            JOIN pg_catalog.pg_class xi ON xi.oid = x.indexrelid
            WHERE xn.nspname = @schema AND xc.relname = @name
              AND x.indisunique AND x.indisvalid AND x.indpred IS NULL AND x.indexprs IS NULL AND x.indnatts = x.indnkeyatts
              AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute b WHERE b.attrelid = x.indrelid AND b.attnum = ANY (x.indkey::int2[]) AND NOT b.attnotnull)
            ORDER BY x.indnkeyatts, xi.relname LIMIT 1)
        """;

    private const string IndexesSql = """
        SELECT ic.relname, pg_catalog.pg_get_indexdef(i.indexrelid),
               EXISTS (SELECT 1 FROM pg_catalog.pg_constraint co WHERE co.conindid = i.indexrelid)
        FROM pg_catalog.pg_index i
        JOIN pg_catalog.pg_class ic ON ic.oid = i.indexrelid
        JOIN pg_catalog.pg_class c ON c.oid = i.indrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relname = @name
        ORDER BY ic.relname
        """;

    // Only columns that exist in every supported version: a failing catalog query would abort an open transaction.
    private const string SchemaIndexesSql = """
        SELECT ic.relname, c.relname, c.relkind::text
        FROM pg_catalog.pg_index i
        JOIN pg_catalog.pg_class ic ON ic.oid = i.indexrelid
        JOIN pg_catalog.pg_class c ON c.oid = i.indrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relkind IN ('r', 'p', 'm')
        ORDER BY ic.relname, c.relname
        """;

    private const string ForeignKeysSql = "SELECT co.conname FROM pg_catalog.pg_constraint co JOIN pg_catalog.pg_class c ON c.oid = co.conrelid JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = @schema AND c.relname = @name AND co.contype = 'f'";

    private const string ConstraintsSql = """
        SELECT co.conname, pg_catalog.pg_get_constraintdef(co.oid, true), co.contype::text
        FROM pg_catalog.pg_constraint co
        JOIN pg_catalog.pg_class c ON c.oid = co.conrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relname = @name
        ORDER BY CASE co.contype WHEN 'p' THEN 0 WHEN 'u' THEN 1 WHEN 'c' THEN 2 ELSE 3 END, co.conname
        """;

    private const string TriggersSql = """
        SELECT t.tgname, pg_catalog.pg_get_triggerdef(t.oid, true)
        FROM pg_catalog.pg_trigger t
        JOIN pg_catalog.pg_class c ON c.oid = t.tgrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relname = @name AND NOT t.tgisinternal
        ORDER BY t.tgname
        """;

    // The same relations whose triggers are listed under them: tables, partitioned and foreign tables.
    private const string SchemaTriggersSql = """
        SELECT t.tgname, c.relname
        FROM pg_catalog.pg_trigger t
        JOIN pg_catalog.pg_class c ON c.oid = t.tgrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = @schema AND c.relkind IN ('r', 'p', 'f') AND NOT t.tgisinternal
        ORDER BY t.tgname, c.relname
        """;

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var triggers = await QueryAsync(
            connection, transaction, SchemaTriggersSql, r => (Name: r.GetString(0), Table: r.GetString(1)), cancellationToken, ("schema", schema)).ConfigureAwait(false);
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
            var schemas = await QueryAsync(connection, transaction, SchemasSql, r => r.GetString(0), cancellationToken).ConfigureAwait(false);
            return schemas.Select(s => Node(RelationalObjectId.Create(DatabaseObjectKind.Schema, s), s, null, s)).ToArray();
        }

        switch (parent.Kind)
        {
            case DatabaseObjectKind.Schema when parent.Parts.Count == 1:
                return await LoadSchemaAsync(connection, transaction, parent, cancellationToken).ConfigureAwait(false);
            case DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView when parent.Parts.Count == 2:
                return await LoadRelationAsync(connection, transaction, parent, cancellationToken).ConfigureAwait(false);
            default:
                return Array.Empty<DatabaseObject>();
        }
    }

    protected override bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Aggregate or DatabaseObjectKind.Trigger
        && container is { Kind: DatabaseObjectKind.Schema, Parts.Count: 1 };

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

        var schema = container!.Parts[0];
        var names = await QueryAsync(
            connection, transaction, kind == DatabaseObjectKind.DataType ? TypesSql : AggregatesSql, r => r.GetString(0),
            cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, schema, n), n, container, schema)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql, r => (Name: r.GetString(0), Table: r.GetString(1), Kind: r.GetString(2)),
            cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(
            RelationalObjectId.Create(i.Kind == "m" ? DatabaseObjectKind.MaterializedView : DatabaseObjectKind.Table, schema, i.Table), i.Name, schema)).ToArray();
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

        var schema = parts[0];

        // No pg_get_aggregatedef, and a CREATE TABLE would not recreate a foreign table.
        if (id.Kind == DatabaseObjectKind.Aggregate
            || (id.Kind == DatabaseObjectKind.Table && parts.Count == 2
                && await ScalarAsync(connection, transaction, "SELECT c.relkind::text " + RelationFilter, schema, parts[1], cancellationToken).ConfigureAwait(false) == "f"))
        {
            return Provider.ScriptUnsupported(id.Kind == DatabaseObjectKind.Aggregate ? "aggregate function" : "foreign table");
        }

        if (id.Kind == DatabaseObjectKind.DataType && parts.Count == 2)
        {
            return await TypeScriptAsync(connection, transaction, schema, parts[1], cancellationToken).ConfigureAwait(false);
        }

        string? script = (id.Kind, parts.Count) switch
        {
            (DatabaseObjectKind.Schema, 1) => $"CREATE SCHEMA {DoubleQuoted(schema)};",
            (DatabaseObjectKind.Table, 2) => await TableScriptAsync(connection, transaction, schema, parts[1], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.View, 2) or (DatabaseObjectKind.MaterializedView, 2) =>
                await ViewScriptAsync(connection, transaction, schema, parts[1], id.Kind == DatabaseObjectKind.MaterializedView, cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Sequence, 2) => await SequenceScriptAsync(connection, transaction, schema, parts[1], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Function, 2) or (DatabaseObjectKind.Procedure, 2) =>
                await ScalarAsync(connection, transaction, """
                    SELECT pg_catalog.pg_get_functiondef(p.oid) FROM pg_catalog.pg_proc p
                    JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
                    WHERE n.nspname = @schema AND p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')' = @name
                    """, schema, parts[1], cancellationToken).ConfigureAwait(false),
            (DatabaseObjectKind.Index, 3) => await ChildScriptAsync(connection, transaction, IndexesSql, schema, parts[1], parts[2], 1, cancellationToken).ConfigureAwait(false) is { } index
                ? index + ";"
                : null,
            (DatabaseObjectKind.Trigger, 3) => await ChildScriptAsync(connection, transaction, TriggersSql, schema, parts[1], parts[2], 1, cancellationToken).ConfigureAwait(false) is { } trigger
                ? trigger + ";"
                : null,
            (DatabaseObjectKind.Constraint, 3) => await ChildScriptAsync(connection, transaction, ConstraintsSql, schema, parts[1], parts[2], 1, cancellationToken).ConfigureAwait(false) is { } constraint
                ? $"ALTER TABLE {DoubleQuoted(schema)}.{DoubleQuoted(parts[1])} ADD CONSTRAINT {DoubleQuoted(parts[2])} {constraint};"
                : null,
            _ => null,
        };

        return script is null ? Provider.ObjectNotFound : script;
    }

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadSchemaAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var schema = parent.Parts[0];
        var relations = await QueryAsync(
            connection, transaction, RelationsSql, r => (Name: r.GetString(0), Kind: r.GetString(1)), cancellationToken, ("schema", schema)).ConfigureAwait(false);
        var routines = await QueryAsync(
            connection, transaction, RoutinesSql, r => (Name: r.GetString(0), Kind: r.GetString(1)), cancellationToken, ("schema", schema)).ConfigureAwait(false);

        var items = new List<DatabaseObject>(relations.Count + routines.Count);
        foreach (var (name, relkind) in relations)
        {
            var kind = relkind switch
            {
                "v" => DatabaseObjectKind.View,
                "m" => DatabaseObjectKind.MaterializedView,
                "S" => DatabaseObjectKind.Sequence,
                _ => DatabaseObjectKind.Table,
            };
            var node = Node(RelationalObjectId.Create(kind, schema, name), name, parent, schema);
            items.Add(relkind == "f" ? Foreign(node) : node);
        }

        foreach (var (signature, prokind) in routines)
        {
            var kind = prokind == "p" ? DatabaseObjectKind.Procedure : DatabaseObjectKind.Function;
            items.Add(Node(RelationalObjectId.Create(kind, schema, signature), signature, parent, schema));
        }

        return items.OrderBy(i => KindOrder(i.Kind)).ThenBy(i => i.Name, StringComparer.Ordinal).ToArray();
    }

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadRelationAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var (schema, table) = (parent.Parts[0], parent.Parts[1]);
        (string, object?)[] args = [("schema", schema), ("name", table)];
        var items = new List<DatabaseObject>();
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql, r => (Name: r.GetString(0), Type: r.GetString(1), Nullable: r.GetBoolean(2), Pk: r.GetBoolean(3)),
            cancellationToken, args).ConfigureAwait(false);
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk)
            ? new HashSet<string>(await QueryAsync(connection, transaction, RowKeySql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false), StringComparer.Ordinal)
            : [];
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, schema, table, c.Name), c.Name, parent, schema, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));

        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        var indexes = await QueryAsync(connection, transaction, IndexesSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(indexes.Select(n => IndexNode(parent, n, schema)));
        var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, schema, table, n), n, parent, schema)));
        MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false));
        var triggers = await QueryAsync(connection, transaction, TriggersSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(triggers.Select(n => TriggerNode(parent, n, schema)));
        return items;
    }

    private async Task<string?> TableScriptAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string table, CancellationToken cancellationToken)
    {
        (string, object?)[] args = [("schema", schema), ("name", table)];
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: r.GetString(0), Type: r.GetString(1), Nullable: r.GetBoolean(2), Default: ColumnDefault(r)),
            cancellationToken, args).ConfigureAwait(false);
        if (columns.Count == 0)
        {
            return null;
        }

        var constraints = await QueryAsync(
            connection, transaction, ConstraintsSql, r => (Name: r.GetString(0), Definition: r.GetString(1)), cancellationToken, args).ConfigureAwait(false);
        var indexes = await QueryAsync(
            connection, transaction, IndexesSql, r => (Definition: r.GetString(1), BacksConstraint: r.GetBoolean(2)), cancellationToken, args).ConfigureAwait(false);

        var lines = columns
            .Select(c => $"    {DoubleQuoted(c.Name)} {c.Type}{c.Default}{(c.Nullable ? string.Empty : " NOT NULL")}")
            .Concat(constraints.Select(c => $"    CONSTRAINT {DoubleQuoted(c.Name)} {c.Definition}"));
        var script = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"CREATE TABLE {DoubleQuoted(schema)}.{DoubleQuoted(table)} (\n")
            .AppendJoin(",\n", lines)
            .Append("\n);");
        foreach (var index in indexes.Where(i => !i.BacksConstraint))
        {
            script.Append('\n').Append(index.Definition).Append(';');
        }

        return script.ToString();
    }

    private async Task<Result<string>> TypeScriptAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string name, CancellationToken cancellationToken)
    {
        (string, object?)[] args = [("schema", schema), ("name", name)];
        var types = await QueryAsync(
            connection, transaction, TypeSql,
            r => (Type: r.GetString(0), Base: NullableString(r, 1), NotNull: r.GetBoolean(2), Default: NullableString(r, 3)),
            cancellationToken, args).ConfigureAwait(false);
        if (types.Count == 0)
        {
            return Provider.ObjectNotFound;
        }

        var type = types[0];
        var qualified = $"{DoubleQuoted(schema)}.{DoubleQuoted(name)}";
        switch (type.Type)
        {
            case "d":
                var checks = await QueryAsync(
                    connection, transaction, DomainChecksSql, r => $" CONSTRAINT {DoubleQuoted(r.GetString(0))} {r.GetString(1)}",
                    cancellationToken, args).ConfigureAwait(false);
                return $"CREATE DOMAIN {qualified} AS {type.Base}{(type.Default is null ? string.Empty : " DEFAULT " + type.Default)}{(type.NotNull ? " NOT NULL" : string.Empty)}{string.Concat(checks)};";
            case "e":
                var labels = await QueryAsync(
                    connection, transaction, EnumLabelsSql, r => "'" + r.GetString(0).Replace("'", "''", StringComparison.Ordinal) + "'",
                    cancellationToken, args).ConfigureAwait(false);
                return $"CREATE TYPE {qualified} AS ENUM ({string.Join(", ", labels)});";
            case "c":
                var fields = await QueryAsync(
                    connection, transaction, CompositeFieldsSql, r => $"    {DoubleQuoted(r.GetString(0))} {r.GetString(1)}",
                    cancellationToken, args).ConfigureAwait(false);
                return $"CREATE TYPE {qualified} AS (\n{string.Join(",\n", fields)}\n);";
            default:
                return Provider.ScriptUnsupported("base or range type");
        }
    }

    private async Task<string?> ViewScriptAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string name, bool materialized, CancellationToken cancellationToken)
    {
        var definition = await ScalarAsync(
            connection, transaction, "SELECT pg_catalog.pg_get_viewdef(c.oid, true) " + RelationFilter, schema, name, cancellationToken).ConfigureAwait(false);
        return definition is null
            ? null
            : $"CREATE {(materialized ? "MATERIALIZED " : string.Empty)}VIEW {DoubleQuoted(schema)}.{DoubleQuoted(name)} AS\n{definition.TrimEnd().TrimEnd(';')};";
    }

    private async Task<string?> SequenceScriptAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, """
                SELECT data_type::text, start_value, increment_by, min_value, max_value, cache_size, cycle
                FROM pg_catalog.pg_sequences WHERE schemaname = @schema AND sequencename = @name
                """,
            r => string.Create(
                CultureInfo.InvariantCulture,
                $"CREATE SEQUENCE {DoubleQuoted(schema)}.{DoubleQuoted(name)} AS {r.GetString(0)} START WITH {r.GetInt64(1)} INCREMENT BY {r.GetInt64(2)} MINVALUE {r.GetInt64(3)} MAXVALUE {r.GetInt64(4)} CACHE {r.GetInt64(5)}{(r.GetBoolean(6) ? " CYCLE" : " NO CYCLE")};"),
            cancellationToken, ("schema", schema), ("name", name)).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    private async Task<string?> ChildScriptAsync(
        DbConnection connection, DbTransaction? transaction, string sql, string schema, string table, string name, int ordinal, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, sql, r => (Name: r.GetString(0), Definition: r.GetString(ordinal)), cancellationToken, ("schema", schema), ("name", table)).ConfigureAwait(false);
        return rows.Where(r => r.Name == name).Select(r => r.Definition).FirstOrDefault();
    }

    private async Task<string?> ScalarAsync(
        DbConnection connection, DbTransaction? transaction, string sql, string schema, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(connection, transaction, sql, r => NullableString(r, 0), cancellationToken, ("schema", schema), ("name", name)).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    /// <summary>Default, identity or generation clause of a column (with a leading space), or empty.</summary>
    private static string ColumnDefault(DbDataReader reader)
    {
        var expression = NullableString(reader, 4);
        return (NullableString(reader, 5), NullableString(reader, 6)) switch
        {
            ("a", _) => " GENERATED ALWAYS AS IDENTITY",
            ("d", _) => " GENERATED BY DEFAULT AS IDENTITY",
            (_, "s") when expression is not null => $" GENERATED ALWAYS AS ({expression}) STORED",
            (_, "v") when expression is not null => $" GENERATED ALWAYS AS ({expression}) VIRTUAL",
            _ when expression is not null => " DEFAULT " + expression,
            _ => string.Empty,
        };
    }

    private static int KindOrder(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Table => 0,
        DatabaseObjectKind.View => 1,
        DatabaseObjectKind.MaterializedView => 2,
        DatabaseObjectKind.Sequence => 3,
        DatabaseObjectKind.Function => 4,
        _ => 5,
    };
}
