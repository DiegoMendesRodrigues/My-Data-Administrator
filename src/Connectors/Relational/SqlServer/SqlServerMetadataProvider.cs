using System.Data.Common;
using System.Globalization;
using System.Text;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;
using static MyDataAdministrator.Connectors.Relational.SqlIdentifier;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>
/// Metadata from the sys catalog views of the session's database: schemas, then tables, views,
/// procedures, functions and sequences, then columns, indexes, constraints and triggers. Object IDs:
/// <c>kind/schema[/table]/name</c>. Requires SQL Server 2017 or later (STRING_AGG).
/// </summary>
internal sealed class SqlServerMetadataProvider(SqlServerProvider provider) : RelationalMetadataProvider(provider)
{
    private const string SchemasSql = """
        SELECT name FROM sys.schemas
        WHERE schema_id < 16384 AND name NOT IN (N'sys', N'INFORMATION_SCHEMA', N'guest')
        ORDER BY name
        """;

    private const string ObjectsSql = """
        SELECT o.name, RTRIM(o.type), CAST(CASE WHEN x.object_id IS NULL THEN 0 ELSE 1 END AS bit)
        FROM sys.objects o JOIN sys.schemas s ON s.schema_id = o.schema_id
        LEFT JOIN sys.external_tables x ON x.object_id = o.object_id
        WHERE s.name = @schema AND o.type IN ('U', 'ET', 'V', 'P', 'FN', 'IF', 'TF', 'SO') AND o.is_ms_shipped = 0
        ORDER BY o.name
        """;

    private const string SynonymsSql = "SELECT name FROM sys.synonyms WHERE schema_id = SCHEMA_ID(@schema) ORDER BY name";

    private const string SynonymSql = "SELECT base_object_name FROM sys.synonyms WHERE schema_id = SCHEMA_ID(@schema) AND name = @name";

    // Under a view its triggers are listed too, so the folder has them.
    private const string SchemaTriggersSql = """
        SELECT t.name, o.name, RTRIM(o.type) FROM sys.triggers t
        JOIN sys.objects o ON o.object_id = t.parent_id
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE s.name = @schema AND o.type IN ('U', 'V') AND o.is_ms_shipped = 0
        ORDER BY t.name, o.name
        """;

    private const string TypesSql = "SELECT name FROM sys.types WHERE is_user_defined = 1 AND schema_id = SCHEMA_ID(@schema) ORDER BY name";

    private const string AggregatesSql = """
        SELECT o.name FROM sys.objects o JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE s.name = @schema AND o.type = 'AF' AND o.is_ms_shipped = 0
        ORDER BY o.name
        """;

    private const string TypeSql = """
        SELECT TYPE_NAME(t.system_type_id), CAST(t.max_length AS int), CAST(t.precision AS int), CAST(t.scale AS int),
               t.is_nullable, CAST(CASE WHEN t.is_table_type = 1 OR t.is_assembly_type = 1 THEN 1 ELSE 0 END AS bit)
        FROM sys.types t WHERE t.is_user_defined = 1 AND t.schema_id = SCHEMA_ID(@schema) AND t.name = @name
        """;

    private const string ExternalTableSql = """
        SELECT 1 FROM sys.external_tables x JOIN sys.schemas s ON s.schema_id = x.schema_id
        WHERE s.name = @schema AND x.name = @name
        """;

    private const string SchemaIndexesSql = """
        SELECT i.name, o.name, RTRIM(o.type) FROM sys.indexes i
        JOIN sys.objects o ON o.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE s.name = @schema AND o.type IN ('U', 'V') AND o.is_ms_shipped = 0 AND i.name IS NOT NULL
        ORDER BY i.name, o.name
        """;

    private const string TableFilter = """

        JOIN sys.objects o ON o.object_id = {0} JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE s.name = @schema AND o.name = @name
        """;

    // Smallest unique index without filter whose key columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT c.name FROM sys.index_columns ic
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE ic.is_included_column = 0 AND ic.object_id = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@name)) AND ic.index_id = (
            SELECT TOP 1 i.index_id FROM sys.indexes i
            WHERE i.object_id = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@name))
              AND i.is_unique = 1 AND i.is_primary_key = 0 AND i.has_filter = 0 AND i.type IN (1, 2)
              AND NOT EXISTS (SELECT 1 FROM sys.index_columns x JOIN sys.columns xc ON xc.object_id = x.object_id AND xc.column_id = x.column_id
                              WHERE x.object_id = i.object_id AND x.index_id = i.index_id AND x.is_included_column = 0 AND xc.is_nullable = 1)
            ORDER BY (SELECT COUNT(*) FROM sys.index_columns y WHERE y.object_id = i.object_id AND y.index_id = i.index_id AND y.is_included_column = 0), i.name)
        ORDER BY ic.key_ordinal
        """;

    private static readonly string ColumnsSql = """
        SELECT c.name,
               TYPE_NAME(c.user_type_id) + CASE
                   WHEN TYPE_NAME(c.user_type_id) IN ('varchar', 'char', 'varbinary', 'binary')
                       THEN '(' + CASE WHEN c.max_length = -1 THEN 'max' ELSE CAST(c.max_length AS varchar(10)) END + ')'
                   WHEN TYPE_NAME(c.user_type_id) IN ('nvarchar', 'nchar')
                       THEN '(' + CASE WHEN c.max_length = -1 THEN 'max' ELSE CAST(c.max_length / 2 AS varchar(10)) END + ')'
                   WHEN TYPE_NAME(c.user_type_id) IN ('decimal', 'numeric')
                       THEN '(' + CAST(c.precision AS varchar(10)) + ',' + CAST(c.scale AS varchar(10)) + ')'
                   WHEN TYPE_NAME(c.user_type_id) IN ('datetime2', 'time', 'datetimeoffset')
                       THEN '(' + CAST(c.scale AS varchar(10)) + ')'
                   ELSE '' END,
               c.is_nullable,
               CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                                      WHERE i.is_primary_key = 1 AND ic.object_id = c.object_id AND ic.column_id = c.column_id) THEN 1 ELSE 0 END AS bit),
               c.is_identity, CAST(idc.seed_value AS nvarchar(64)), CAST(idc.increment_value AS nvarchar(64)),
               dc.definition, cc.definition, dc.name
        FROM sys.columns c
        LEFT JOIN sys.identity_columns idc ON idc.object_id = c.object_id AND idc.column_id = c.column_id
        LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
        LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
        """ + string.Format(CultureInfo.InvariantCulture, TableFilter, "c.object_id") + " ORDER BY c.column_id";

    // One subquery per STRING_AGG: two different WITHIN GROUP orders in one scope raise error 8711.
    private static readonly string IndexesSql = """
        SELECT i.name, i.is_unique, i.type_desc, i.is_primary_key, i.is_unique_constraint, i.filter_definition,
               (SELECT STRING_AGG(QUOTENAME(c.name) + CASE WHEN ic.is_descending_key = 1 THEN ' DESC' ELSE '' END, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal)
                FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0),
               (SELECT STRING_AGG(QUOTENAME(c.name), ', ') WITHIN GROUP (ORDER BY ic.index_column_id)
                FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1)
        FROM sys.indexes i
        """ + string.Format(CultureInfo.InvariantCulture, TableFilter, "i.object_id") + """
         AND i.name IS NOT NULL
        ORDER BY i.name
        """;

    private static readonly string ForeignKeysSql = """
        SELECT fk.name,
               STRING_AGG(QUOTENAME(pc.name), ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id),
               QUOTENAME(rs.name) + '.' + QUOTENAME(ro.name),
               STRING_AGG(QUOTENAME(rc.name), ', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id),
               fk.delete_referential_action_desc, fk.update_referential_action_desc
        FROM sys.foreign_keys fk
        JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
        JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
        JOIN sys.objects ro ON ro.object_id = fk.referenced_object_id
        JOIN sys.schemas rs ON rs.schema_id = ro.schema_id
        JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
        """ + string.Format(CultureInfo.InvariantCulture, TableFilter, "fk.parent_object_id") + """

        GROUP BY fk.name, rs.name, ro.name, fk.delete_referential_action_desc, fk.update_referential_action_desc
        ORDER BY fk.name
        """;

    private static readonly string ChecksSql = "SELECT cc.name, cc.definition FROM sys.check_constraints cc "
        + string.Format(CultureInfo.InvariantCulture, TableFilter, "cc.parent_object_id") + " ORDER BY cc.name";

    private static readonly string TriggersSql = "SELECT t.name, OBJECT_DEFINITION(t.object_id) FROM sys.triggers t "
        + string.Format(CultureInfo.InvariantCulture, TableFilter, "t.parent_id") + " ORDER BY t.name";

    protected override bool HasFolder(RelationalObjectId? container, DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Aggregate
            or DatabaseObjectKind.Synonym or DatabaseObjectKind.Trigger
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
            connection, transaction,
            kind switch { DatabaseObjectKind.DataType => TypesSql, DatabaseObjectKind.Synonym => SynonymsSql, _ => AggregatesSql },
            r => r.GetString(0),
            cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, schema, n), n, container, schema)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql, r => (Name: r.GetString(0), Table: r.GetString(1), Type: r.GetString(2)),
            cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(
            RelationalObjectId.Create(i.Type == "V" ? DatabaseObjectKind.View : DatabaseObjectKind.Table, schema, i.Table), i.Name, schema)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var schema = container!.Parts[0];
        var triggers = await QueryAsync(
            connection, transaction, SchemaTriggersSql, r => (Name: r.GetString(0), Table: r.GetString(1), Type: r.GetString(2)),
            cancellationToken, ("schema", schema)).ConfigureAwait(false);
        return triggers.Select(t => TriggerNode(
            RelationalObjectId.Create(t.Type == "V" ? DatabaseObjectKind.View : DatabaseObjectKind.Table, schema, t.Table), t.Name, schema)).ToArray();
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

        if (parent.Kind == DatabaseObjectKind.Schema && parent.Parts.Count == 1)
        {
            var schema = parent.Parts[0];
            var objects = await QueryAsync(
                connection, transaction, ObjectsSql, r => (Name: r.GetString(0), Type: r.GetString(1), External: r.GetBoolean(2)),
                cancellationToken, ("schema", schema)).ConfigureAwait(false);
            return objects
                .Select(o => (o.Name, External: o.External || o.Type == "ET", Kind: o.Type switch
                {
                    "U" or "ET" => DatabaseObjectKind.Table,
                    "V" => DatabaseObjectKind.View,
                    "P" => DatabaseObjectKind.Procedure,
                    "SO" => DatabaseObjectKind.Sequence,
                    _ => DatabaseObjectKind.Function,
                }))
                .OrderBy(o => KindOrder(o.Kind)).ThenBy(o => o.Name, StringComparer.Ordinal)
                .Select(o =>
                {
                    var node = Node(RelationalObjectId.Create(o.Kind, schema, o.Name), o.Name, parent, schema);
                    return o.External ? Foreign(node) : node;
                })
                .ToArray();
        }

        if (parent.Kind is not (DatabaseObjectKind.Table or DatabaseObjectKind.View) || parent.Parts.Count != 2)
        {
            return Array.Empty<DatabaseObject>();
        }

        var definition = await LoadTableAsync(connection, transaction, parent.Parts[0], parent.Parts[1], cancellationToken).ConfigureAwait(false);
        var (s, t) = (parent.Parts[0], parent.Parts[1]);
        var items = new List<DatabaseObject>();
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !definition.Columns.Any(c => c.PrimaryKey)
            ? new HashSet<string>(
                await QueryAsync(connection, transaction, RowKeySql, r => r.GetString(0), cancellationToken, ("schema", s), ("name", t)).ConfigureAwait(false),
                StringComparer.Ordinal)
            : [];
        items.AddRange(definition.Columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, s, t, c.Name), c.Name, parent, s, c.Type, c.Nullable, c.PrimaryKey, rowKey.Contains(c.Name))));
        items.AddRange(definition.Indexes.Select(i => IndexNode(parent, i.Name, s)));
        items.AddRange(definition.ConstraintNames().Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, s, t, n), n, parent, s)));
        MarkForeignKeys(items, definition.ForeignKeys.Select(f => f.Name));
        items.AddRange(definition.Triggers.Select(tr => TriggerNode(parent, tr.Name, s)));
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

        // An aggregate lives in an assembly; a CREATE TABLE would not recreate an external table.
        if (id.Kind == DatabaseObjectKind.Aggregate)
        {
            return Provider.ScriptUnsupported("aggregate function");
        }

        if (id.Kind == DatabaseObjectKind.Table && parts.Count == 2
            && (await QueryAsync(connection, transaction, ExternalTableSql, r => r.GetInt32(0), cancellationToken, ("schema", parts[0]), ("name", parts[1])).ConfigureAwait(false)).Count > 0)
        {
            return Provider.ScriptUnsupported("external table");
        }

        if (id.Kind == DatabaseObjectKind.DataType && parts.Count == 2)
        {
            return await TypeScriptAsync(connection, transaction, parts[0], parts[1], cancellationToken).ConfigureAwait(false);
        }

        string? script = null;
        switch (id.Kind, parts.Count)
        {
            case (DatabaseObjectKind.Schema, 1):
                script = $"CREATE SCHEMA {Bracketed(parts[0])};";
                break;
            case (DatabaseObjectKind.View or DatabaseObjectKind.Procedure or DatabaseObjectKind.Function, 2):
                script = (await QueryAsync(
                    connection, transaction,
                    "SELECT m.definition FROM sys.sql_modules m " + string.Format(CultureInfo.InvariantCulture, TableFilter, "m.object_id"),
                    r => NullableString(r, 0), cancellationToken, ("schema", parts[0]), ("name", parts[1])).ConfigureAwait(false)).FirstOrDefault()?.Trim();
                break;
            case (DatabaseObjectKind.Sequence, 2):
                script = (await QueryAsync(
                    connection, transaction,
                    "SELECT TYPE_NAME(q.user_type_id), CAST(q.start_value AS nvarchar(64)), CAST(q.increment AS nvarchar(64)), CAST(q.minimum_value AS nvarchar(64)), CAST(q.maximum_value AS nvarchar(64)), q.is_cycling, q.is_cached, q.cache_size FROM sys.sequences q "
                        + string.Format(CultureInfo.InvariantCulture, TableFilter, "q.object_id"),
                    r => string.Create(
                        CultureInfo.InvariantCulture,
                        $"CREATE SEQUENCE {Bracketed(parts[0])}.{Bracketed(parts[1])} AS {r.GetString(0)} START WITH {r.GetString(1)} INCREMENT BY {r.GetString(2)} MINVALUE {r.GetString(3)} MAXVALUE {r.GetString(4)}{(r.GetBoolean(6) ? (r.IsDBNull(7) ? " CACHE" : $" CACHE {r.GetInt32(7)}") : " NO CACHE")}{(r.GetBoolean(5) ? " CYCLE" : " NO CYCLE")};"),
                    cancellationToken, ("schema", parts[0]), ("name", parts[1])).ConfigureAwait(false)).FirstOrDefault();
                break;
            case (DatabaseObjectKind.Synonym, 2):
                // base_object_name is stored already quoted.
                script = (await QueryAsync(connection, transaction, SynonymSql, r => r.GetString(0), cancellationToken, ("schema", parts[0]), ("name", parts[1]))
                    .ConfigureAwait(false)).FirstOrDefault() is { } target
                    ? $"CREATE SYNONYM {Bracketed(parts[0])}.{Bracketed(parts[1])} FOR {target};"
                    : null;
                break;
            case (DatabaseObjectKind.Table, 2):
                var table = await LoadTableAsync(connection, transaction, parts[0], parts[1], cancellationToken).ConfigureAwait(false);
                script = table.Columns.Count == 0 ? null : table.CreateScript(parts[0], parts[1]);
                break;
            case (DatabaseObjectKind.Index or DatabaseObjectKind.Constraint or DatabaseObjectKind.Trigger, 3):
                var parentTable = await LoadTableAsync(connection, transaction, parts[0], parts[1], cancellationToken).ConfigureAwait(false);
                script = parentTable.ChildScript(id.Kind, parts[0], parts[1], parts[2]);
                break;
        }

        return script is null ? Provider.ObjectNotFound : script;
    }

    /// <summary>The script of an alias type; table types and CLR types have none.</summary>
    private async Task<Result<string>> TypeScriptAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string name, CancellationToken cancellationToken)
    {
        var types = await QueryAsync(
            connection, transaction, TypeSql,
            r => (Base: NullableString(r, 0), Length: r.GetInt32(1), Precision: r.GetInt32(2), Scale: r.GetInt32(3), Nullable: r.GetBoolean(4), Other: r.GetBoolean(5)),
            cancellationToken, ("schema", schema), ("name", name)).ConfigureAwait(false);
        if (types.Count == 0)
        {
            return Provider.ObjectNotFound;
        }

        var type = types[0];
        if (type.Other || type.Base is null)
        {
            return Provider.ScriptUnsupported("table or CLR type");
        }

        var size = type.Base switch
        {
            "varchar" or "char" or "varbinary" or "binary" => type.Length == -1 ? "(max)" : string.Create(CultureInfo.InvariantCulture, $"({type.Length})"),
            "nvarchar" or "nchar" => type.Length == -1 ? "(max)" : string.Create(CultureInfo.InvariantCulture, $"({type.Length / 2})"),
            "decimal" or "numeric" => string.Create(CultureInfo.InvariantCulture, $"({type.Precision},{type.Scale})"),
            "datetime2" or "time" or "datetimeoffset" => string.Create(CultureInfo.InvariantCulture, $"({type.Scale})"),
            _ => string.Empty,
        };
        return $"CREATE TYPE {Bracketed(schema)}.{Bracketed(name)} FROM {type.Base}{size}{(type.Nullable ? " NULL" : " NOT NULL")};";
    }

    private async Task<TableDefinition> LoadTableAsync(
        DbConnection connection, DbTransaction? transaction, string schema, string table, CancellationToken cancellationToken)
    {
        (string, object?)[] args = [("schema", schema), ("name", table)];
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => new ColumnRow(
                r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3), r.GetBoolean(4),
                NullableString(r, 5), NullableString(r, 6), NullableString(r, 7), NullableString(r, 8), NullableString(r, 9)),
            cancellationToken, args).ConfigureAwait(false);
        var indexes = await QueryAsync(
            connection, transaction, IndexesSql,
            r => new IndexRow(
                r.GetString(0), r.GetBoolean(1), r.GetString(2), r.GetBoolean(3), r.GetBoolean(4),
                NullableString(r, 5), NullableString(r, 6) ?? string.Empty, NullableString(r, 7)),
            cancellationToken, args).ConfigureAwait(false);
        var foreignKeys = await QueryAsync(
            connection, transaction, ForeignKeysSql,
            r => new ForeignKeyRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)),
            cancellationToken, args).ConfigureAwait(false);
        var checks = await QueryAsync(
            connection, transaction, ChecksSql, r => (Name: r.GetString(0), Definition: r.GetString(1)), cancellationToken, args).ConfigureAwait(false);
        var triggers = await QueryAsync(
            connection, transaction, TriggersSql, r => (Name: r.GetString(0), Definition: NullableString(r, 1)), cancellationToken, args).ConfigureAwait(false);
        return new TableDefinition(columns, indexes, foreignKeys, checks, triggers);
    }

    private static int KindOrder(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Table => 0,
        DatabaseObjectKind.View => 1,
        DatabaseObjectKind.Procedure => 2,
        DatabaseObjectKind.Function => 3,
        _ => 4,
    };

    private sealed record ColumnRow(
        string Name, string Type, bool Nullable, bool PrimaryKey, bool Identity, string? Seed, string? Increment,
        string? Default, string? Computed, string? DefaultName);

    private sealed record IndexRow(
        string Name, bool Unique, string TypeDescription, bool PrimaryKey, bool UniqueConstraint, string? Filter, string Keys, string? Included)
    {
        public bool BacksConstraint => PrimaryKey || UniqueConstraint;

        public string ConstraintClause =>
            $"{(PrimaryKey ? "PRIMARY KEY" : "UNIQUE")} {TypeDescription} ({Keys})";

        public string CreateScript(string schema, string table) =>
            $"CREATE {(Unique ? "UNIQUE " : string.Empty)}{TypeDescription} INDEX {Bracketed(Name)} ON {Bracketed(schema)}.{Bracketed(table)} ({Keys})"
            + (Included is null ? string.Empty : $" INCLUDE ({Included})")
            + (Filter is null ? string.Empty : $" WHERE {Filter}") + ";";
    }

    private sealed record ForeignKeyRow(string Name, string Columns, string Target, string TargetColumns, string OnDelete, string OnUpdate)
    {
        public string Clause =>
            $"FOREIGN KEY ({Columns}) REFERENCES {Target} ({TargetColumns})"
            + (OnDelete == "NO_ACTION" ? string.Empty : " ON DELETE " + OnDelete.Replace('_', ' '))
            + (OnUpdate == "NO_ACTION" ? string.Empty : " ON UPDATE " + OnUpdate.Replace('_', ' '));
    }

    private sealed record TableDefinition(
        IReadOnlyList<ColumnRow> Columns,
        IReadOnlyList<IndexRow> Indexes,
        IReadOnlyList<ForeignKeyRow> ForeignKeys,
        IReadOnlyList<(string Name, string Definition)> Checks,
        IReadOnlyList<(string Name, string? Definition)> Triggers)
    {
        public IEnumerable<string> ConstraintNames() =>
            Indexes.Where(i => i.BacksConstraint).Select(i => i.Name)
                .Concat(ForeignKeys.Select(f => f.Name))
                .Concat(Checks.Select(c => c.Name))
                .Concat(Columns.Where(c => c.DefaultName is not null).Select(c => c.DefaultName!));

        public string CreateScript(string schema, string table)
        {
            var lines = Columns.Select(ColumnLine)
                .Concat(Indexes.Where(i => i.BacksConstraint).Select(i => $"    CONSTRAINT {Bracketed(i.Name)} {i.ConstraintClause}"))
                .Concat(ForeignKeys.Select(f => $"    CONSTRAINT {Bracketed(f.Name)} {f.Clause}"))
                .Concat(Checks.Select(c => $"    CONSTRAINT {Bracketed(c.Name)} CHECK {c.Definition}"));
            var script = new StringBuilder()
                .Append(CultureInfo.InvariantCulture, $"CREATE TABLE {Bracketed(schema)}.{Bracketed(table)} (\n")
                .AppendJoin(",\n", lines)
                .Append("\n);");
            foreach (var index in Indexes.Where(i => !i.BacksConstraint))
            {
                script.Append('\n').Append(index.CreateScript(schema, table));
            }

            return script.ToString();
        }

        public string? ChildScript(DatabaseObjectKind kind, string schema, string table, string name)
        {
            var target = $"{Bracketed(schema)}.{Bracketed(table)}";
            switch (kind)
            {
                case DatabaseObjectKind.Index:
                    return Indexes.FirstOrDefault(i => i.Name == name) is { } index
                        ? index.BacksConstraint ? $"ALTER TABLE {target} ADD CONSTRAINT {Bracketed(name)} {index.ConstraintClause};" : index.CreateScript(schema, table)
                        : null;
                case DatabaseObjectKind.Trigger:
                    return Triggers.FirstOrDefault(t => t.Name == name).Definition?.Trim();
                default:
                    if (Indexes.FirstOrDefault(i => i.BacksConstraint && i.Name == name) is { } key)
                    {
                        return $"ALTER TABLE {target} ADD CONSTRAINT {Bracketed(name)} {key.ConstraintClause};";
                    }

                    if (ForeignKeys.FirstOrDefault(f => f.Name == name) is { } foreignKey)
                    {
                        return $"ALTER TABLE {target} ADD CONSTRAINT {Bracketed(name)} {foreignKey.Clause};";
                    }

                    if (Checks.FirstOrDefault(c => c.Name == name) is { Name: not null } check)
                    {
                        return $"ALTER TABLE {target} ADD CONSTRAINT {Bracketed(name)} CHECK {check.Definition};";
                    }

                    return Columns.FirstOrDefault(c => c.DefaultName == name) is { } column
                        ? $"ALTER TABLE {target} ADD CONSTRAINT {Bracketed(name)} DEFAULT {column.Default} FOR {Bracketed(column.Name)};"
                        : null;
            }
        }

        private static string ColumnLine(ColumnRow c)
        {
            if (c.Computed is not null)
            {
                return $"    {Bracketed(c.Name)} AS {c.Computed}";
            }

            var line = new StringBuilder().Append(CultureInfo.InvariantCulture, $"    {Bracketed(c.Name)} {c.Type}");
            if (c.Identity)
            {
                line.Append(CultureInfo.InvariantCulture, $" IDENTITY({c.Seed ?? "1"},{c.Increment ?? "1"})");
            }

            line.Append(c.Nullable ? " NULL" : " NOT NULL");
            if (c.Default is not null)
            {
                line.Append(CultureInfo.InvariantCulture, $" CONSTRAINT {Bracketed(c.DefaultName!)} DEFAULT {c.Default}");
            }

            return line.ToString();
        }
    }
}
