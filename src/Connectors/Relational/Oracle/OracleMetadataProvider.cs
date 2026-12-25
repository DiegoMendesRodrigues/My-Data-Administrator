using System.Data.Common;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>
/// Metadata from the <c>ALL_*</c> views: schemas (users that Oracle does not maintain), then tables, views, materialized
/// views, sequences, functions, procedures and packages (with no children), then columns, indexes, constraints and triggers. The create script comes
/// from <c>DBMS_METADATA</c>, which needs access to the object. Object IDs: <c>kind/owner[/table]/name</c>.
/// </summary>
internal sealed class OracleMetadataProvider(OracleProvider provider) : RelationalMetadataProvider(provider)
{
    private const string SchemasSql = "SELECT username FROM all_users WHERE oracle_maintained = 'N' ORDER BY username";

    private const string TablesSql = """
        SELECT table_name FROM all_tables
        WHERE owner = :owner AND nested = 'NO' AND (iot_type IS NULL OR iot_type = 'IOT') AND table_name NOT LIKE 'BIN$%'
          AND table_name NOT IN (SELECT mview_name FROM all_mviews WHERE owner = :owner)
        ORDER BY table_name
        """;

    private const string ViewsSql = "SELECT view_name FROM all_views WHERE owner = :owner ORDER BY view_name";

    private const string MaterializedViewsSql = "SELECT mview_name FROM all_mviews WHERE owner = :owner ORDER BY mview_name";

    private const string SequencesSql = "SELECT sequence_name FROM all_sequences WHERE sequence_owner = :owner ORDER BY sequence_name";

    private const string RoutinesSql = """
        SELECT object_name, object_type FROM all_objects
        WHERE owner = :owner AND object_type IN ('PROCEDURE', 'FUNCTION')
          AND NOT (object_type = 'FUNCTION' AND object_name IN (
              SELECT object_name FROM all_procedures
              WHERE owner = :owner AND object_type = 'FUNCTION' AND aggregate = 'YES' AND procedure_name IS NULL))
        ORDER BY object_name
        """;

    private const string ExternalTablesSql = "SELECT table_name FROM all_external_tables WHERE owner = :owner";

    private const string TypesSql = @"SELECT type_name FROM all_types WHERE owner = :owner AND type_name NOT LIKE 'SYS\_PLSQL\_%' ESCAPE '\' ORDER BY type_name";

    private const string AggregatesSql = """
        SELECT object_name FROM all_procedures
        WHERE owner = :owner AND object_type = 'FUNCTION' AND aggregate = 'YES' AND procedure_name IS NULL
        ORDER BY object_name
        """;

    private const string PackagesSql = "SELECT object_name FROM all_objects WHERE owner = :owner AND object_type = 'PACKAGE' ORDER BY object_name";

    private const string PackageBodySql = "SELECT object_name FROM all_objects WHERE owner = :owner AND object_type = 'PACKAGE BODY' AND object_name = :name";

    private const string SynonymsSql = "SELECT synonym_name FROM all_synonyms WHERE owner = :owner ORDER BY synonym_name";

    private const string SchemaTriggersSql = """
        SELECT t.trigger_name, t.table_name, CASE WHEN m.mview_name IS NULL THEN 0 ELSE 1 END
        FROM all_triggers t LEFT JOIN all_mviews m ON m.owner = t.table_owner AND m.mview_name = t.table_name
        WHERE t.table_owner = :owner AND t.table_name NOT LIKE 'BIN$%'
          AND (m.mview_name IS NOT NULL OR t.table_name IN (
              SELECT table_name FROM all_tables WHERE owner = :owner AND nested = 'NO' AND (iot_type IS NULL OR iot_type = 'IOT')))
        ORDER BY t.trigger_name, t.table_name
        """;

    private const string ColumnsSql = """
        SELECT c.column_name, c.data_type, c.data_length, c.data_precision, c.data_scale, c.char_length, c.char_used, c.nullable,
               CASE WHEN EXISTS (
                   SELECT 1 FROM all_constraints k JOIN all_cons_columns kc ON kc.owner = k.owner AND kc.constraint_name = k.constraint_name
                   WHERE k.owner = c.owner AND k.table_name = c.table_name AND k.constraint_type = 'P' AND kc.column_name = c.column_name)
                    THEN 1 ELSE 0 END
        FROM all_tab_columns c
        WHERE c.owner = :owner AND c.table_name = :name
        ORDER BY c.column_id
        """;

    // Smallest usable unique index (a plain unique index or the one behind a unique constraint) whose columns are all NOT NULL table
    // columns; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT ic.column_name FROM all_ind_columns ic
        WHERE ic.index_owner = :owner AND ic.index_name = (
            SELECT index_name FROM (
                SELECT i.index_name FROM all_indexes i
                WHERE i.table_owner = :owner AND i.table_name = :name AND i.uniqueness = 'UNIQUE' AND i.index_type = 'NORMAL'
                  AND i.status = 'VALID' AND i.visibility = 'VISIBLE'
                  AND NOT EXISTS (
                      SELECT 1 FROM all_ind_columns x LEFT JOIN all_tab_columns t
                        ON t.owner = x.table_owner AND t.table_name = x.table_name AND t.column_name = x.column_name
                      WHERE x.index_owner = i.owner AND x.index_name = i.index_name AND (t.column_name IS NULL OR t.nullable = 'Y'))
                ORDER BY (SELECT COUNT(*) FROM all_ind_columns y WHERE y.index_owner = i.owner AND y.index_name = i.index_name), i.index_name)
            WHERE ROWNUM = 1)
        ORDER BY ic.column_position
        """;

    private const string IndexesSql = """
        SELECT index_name FROM all_indexes
        WHERE table_owner = :owner AND table_name = :name AND index_type NOT LIKE 'LOB%' ORDER BY index_name
        """;

    private const string SchemaIndexesSql = """
        SELECT i.index_name, i.table_name, CASE WHEN m.mview_name IS NULL THEN 0 ELSE 1 END
        FROM all_indexes i LEFT JOIN all_mviews m ON m.owner = i.table_owner AND m.mview_name = i.table_name
        WHERE i.table_owner = :owner AND i.index_type NOT LIKE 'LOB%' AND i.table_name NOT LIKE 'BIN$%'
          AND (m.mview_name IS NOT NULL OR i.table_name IN (
              SELECT table_name FROM all_tables WHERE owner = :owner AND nested = 'NO' AND (iot_type IS NULL OR iot_type = 'IOT')))
        ORDER BY i.index_name, i.table_name
        """;

    private const string ForeignKeysSql = "SELECT constraint_name FROM all_constraints WHERE owner = :owner AND table_name = :name AND constraint_type = 'R'";

    private const string ConstraintsSql = """
        SELECT constraint_name, constraint_type FROM all_constraints
        WHERE owner = :owner AND table_name = :name AND constraint_type IN ('P', 'U', 'R', 'C')
          AND NOT (constraint_type = 'C' AND REGEXP_LIKE(search_condition_vc, '^"[^"]+" IS NOT NULL$'))
        ORDER BY CASE constraint_type WHEN 'P' THEN 0 WHEN 'U' THEN 1 WHEN 'C' THEN 2 ELSE 3 END, constraint_name
        """;

    private const string TriggersSql = "SELECT trigger_name FROM all_triggers WHERE table_owner = :owner AND table_name = :name ORDER BY trigger_name";

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var owner = container!.Parts[0];
        var triggers = await QueryAsync(
            connection, transaction, SchemaTriggersSql,
            r => (Name: r.GetString(0), Table: r.GetString(1), Materialized: Convert.ToInt32(r.GetValue(2), System.Globalization.CultureInfo.InvariantCulture) == 1),
            cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return triggers.Select(t => TriggerNode(
            RelationalObjectId.Create(t.Materialized ? DatabaseObjectKind.MaterializedView : DatabaseObjectKind.Table, owner, t.Table), t.Name, owner)).ToArray();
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
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Aggregate or DatabaseObjectKind.Package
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

        var owner = container!.Parts[0];
        var names = await QueryAsync(
            connection, transaction,
            kind switch
            {
                DatabaseObjectKind.DataType => TypesSql,
                DatabaseObjectKind.Package => PackagesSql,
                DatabaseObjectKind.Synonym => SynonymsSql,
                _ => AggregatesSql,
            },
            r => r.GetString(0),
            cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, owner, n), n, container, owner)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var owner = container!.Parts[0];
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql,
            r => (Name: r.GetString(0), Table: r.GetString(1), Materialized: Convert.ToInt32(r.GetValue(2), System.Globalization.CultureInfo.InvariantCulture) == 1),
            cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(
            RelationalObjectId.Create(i.Materialized ? DatabaseObjectKind.MaterializedView : DatabaseObjectKind.Table, owner, i.Table), i.Name, owner)).ToArray();
    }

    protected override async Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken)
    {
        var parts = id.Parts;
        var owner = parts[0];
        string? type;
        string name;
        switch ((id.Kind, parts.Count))
        {
            case (DatabaseObjectKind.Package, 2):
                return await PackageScriptAsync(connection, transaction, owner, parts[1], cancellationToken).ConfigureAwait(false);
            case (DatabaseObjectKind.Table, 2):
                (type, name) = ("TABLE", parts[1]);
                break;
            case (DatabaseObjectKind.View, 2):
                (type, name) = ("VIEW", parts[1]);
                break;
            case (DatabaseObjectKind.MaterializedView, 2):
                (type, name) = ("MATERIALIZED_VIEW", parts[1]);
                break;
            case (DatabaseObjectKind.Sequence, 2):
                (type, name) = ("SEQUENCE", parts[1]);
                break;
            case (DatabaseObjectKind.Function, 2):
                (type, name) = ("FUNCTION", parts[1]);
                break;
            case (DatabaseObjectKind.Procedure, 2):
                (type, name) = ("PROCEDURE", parts[1]);
                break;
            case (DatabaseObjectKind.Synonym, 2):
                (type, name) = ("SYNONYM", parts[1]);
                break;
            case (DatabaseObjectKind.DataType, 2):
                (type, name) = ("TYPE", parts[1]);
                break;
            case (DatabaseObjectKind.Aggregate, 2):
                (type, name) = ("FUNCTION", parts[1]);
                break;
            case (DatabaseObjectKind.Index, 3):
                (type, name) = ("INDEX", parts[2]);
                break;
            case (DatabaseObjectKind.Trigger, 3):
                (type, name) = ("TRIGGER", parts[2]);
                break;
            case (DatabaseObjectKind.Constraint, 3):
                var kinds = await QueryAsync(
                    connection, transaction, "SELECT constraint_type FROM all_constraints WHERE owner = :owner AND constraint_name = :name",
                    r => r.GetString(0), cancellationToken, ("owner", owner), ("name", parts[2])).ConfigureAwait(false);
                if (kinds.Count == 0)
                {
                    return Provider.ObjectNotFound;
                }

                (type, name) = (kinds[0] == "R" ? "REF_CONSTRAINT" : "CONSTRAINT", parts[2]);
                break;
            default:
                return Provider.ScriptUnsupported(id.Kind.ToString());
        }

        return await DdlAsync(connection, transaction, type, name, owner, cancellationToken).ConfigureAwait(false) is { } ddl ? ddl : Provider.ObjectNotFound;
    }

    private async Task<string?> DdlAsync(
        DbConnection connection, DbTransaction? transaction, string type, string name, string owner, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, "SELECT DBMS_METADATA.GET_DDL(:type, :name, :owner) FROM DUAL",
            r => Provider.ReadValue(r, 0)?.ToString(), cancellationToken, ("type", type), ("name", name), ("owner", owner)).ConfigureAwait(false);
        return rows.FirstOrDefault()?.Trim() is { Length: > 0 } ddl ? ddl : null;
    }

    /// <summary>The specification and, when it is visible, the body: each PL/SQL block ends with its own <c>/</c>.</summary>
    private async Task<Result<string>> PackageScriptAsync(
        DbConnection connection, DbTransaction? transaction, string owner, string name, CancellationToken cancellationToken)
    {
        if (await DdlAsync(connection, transaction, "PACKAGE_SPEC", name, owner, cancellationToken).ConfigureAwait(false) is not { } specification)
        {
            return Provider.ObjectNotFound;
        }

        var script = specification + "\n/";
        var bodies = await QueryAsync(
            connection, transaction, PackageBodySql, r => r.GetString(0), cancellationToken, ("owner", owner), ("name", name)).ConfigureAwait(false);
        if (bodies.Count > 0
            && await DdlAsync(connection, transaction, "PACKAGE_BODY", name, owner, cancellationToken).ConfigureAwait(false) is { } body)
        {
            script += "\n\n" + body + "\n/";
        }

        return script;
    }

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadSchemaAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var owner = parent.Parts[0];
        var items = new List<DatabaseObject>();

        async Task AddAsync(string sql, DatabaseObjectKind kind)
        {
            var names = await QueryAsync(connection, transaction, sql, r => r.GetString(0), cancellationToken, ("owner", owner)).ConfigureAwait(false);
            items.AddRange(names.Select(n => Node(RelationalObjectId.Create(kind, owner, n), n, parent, owner)));
        }

        await AddAsync(TablesSql, DatabaseObjectKind.Table).ConfigureAwait(false);
        var external = (await QueryAsync(connection, transaction, ExternalTablesSql, r => r.GetString(0), cancellationToken, ("owner", owner)).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < items.Count; i++)
        {
            if (external.Contains(items[i].Name))
            {
                items[i] = Foreign(items[i]);
            }
        }

        await AddAsync(ViewsSql, DatabaseObjectKind.View).ConfigureAwait(false);
        await AddAsync(MaterializedViewsSql, DatabaseObjectKind.MaterializedView).ConfigureAwait(false);
        await AddAsync(SequencesSql, DatabaseObjectKind.Sequence).ConfigureAwait(false);
        var routines = await QueryAsync(
            connection, transaction, RoutinesSql, r => (Name: r.GetString(0), Type: r.GetString(1)), cancellationToken, ("owner", owner)).ConfigureAwait(false);
        items.AddRange(routines.Select(r =>
        {
            var kind = r.Type == "PROCEDURE" ? DatabaseObjectKind.Procedure : DatabaseObjectKind.Function;
            return Node(RelationalObjectId.Create(kind, owner, r.Name), r.Name, parent, owner);
        }));
        return items;
    }

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadRelationAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var (owner, table) = (parent.Parts[0], parent.Parts[1]);
        (string, object?)[] args = [("owner", owner), ("name", table)];
        var items = new List<DatabaseObject>();
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: r.GetString(0),
                Type: OracleTypes.Format(r.GetString(1), Number(r, 2), Number(r, 3), Number(r, 4), Number(r, 5), r.IsDBNull(6) ? null : r.GetString(6)),
                Nullable: r.GetString(7) == "Y",
                Pk: Convert.ToInt32(r.GetValue(8), System.Globalization.CultureInfo.InvariantCulture) == 1),
            cancellationToken, args).ConfigureAwait(false);
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk)
            ? new HashSet<string>(await QueryAsync(connection, transaction, RowKeySql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false), StringComparer.Ordinal)
            : [];
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, owner, table, c.Name), c.Name, parent, owner, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));

        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        var indexes = await QueryAsync(connection, transaction, IndexesSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(indexes.Select(n => IndexNode(parent, n, owner)));
        var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, owner, table, n), n, parent, owner)));
        MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false));
        var triggers = await QueryAsync(connection, transaction, TriggersSql, r => r.GetString(0), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(triggers.Select(n => TriggerNode(parent, n, owner)));
        return items;
    }

    private static int? Number(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);
}
