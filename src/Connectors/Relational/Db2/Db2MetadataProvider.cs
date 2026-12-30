using System.Data.Common;
using System.Globalization;
using System.Text;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Metadata from <c>SYSCAT</c>: schemas (the ones the system does not own), then tables, views, materialized query tables,
/// sequences, functions and procedures, then columns, indexes, constraints and triggers. The create script of a table is rebuilt
/// from its columns and keys; views, routines and triggers keep the text the catalog stores. Object IDs: <c>kind/schema[/table]/name</c>.
/// </summary>
internal sealed class Db2MetadataProvider(Db2Provider provider) : RelationalMetadataProvider(provider)
{
    private const string SchemasSql = """
        SELECT SCHEMANAME FROM SYSCAT.SCHEMATA
        WHERE DEFINER <> 'SYSIBM' AND SCHEMANAME NOT LIKE 'SYS%' AND SCHEMANAME NOT IN ('NULLID', 'SQLJ', 'IBM_RTMON')
        ORDER BY SCHEMANAME
        """;

    private const string TablesSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TYPE = 'T' ORDER BY TABNAME";

    private const string ViewsSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TYPE = 'V' ORDER BY TABNAME";

    private const string MaterializedViewsSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TYPE = 'S' ORDER BY TABNAME";

    // Nicknames are the foreign tables of a federated database.
    private const string NicknamesSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TYPE = 'N' ORDER BY TABNAME";

    private const string TypesSql = "SELECT TYPENAME FROM SYSCAT.DATATYPES WHERE TYPESCHEMA = @owner AND METATYPE <> 'S' ORDER BY TYPENAME";

    private const string ModulesSql = "SELECT MODULENAME FROM SYSCAT.MODULES WHERE MODULESCHEMA = @owner AND MODULETYPE = 'M' ORDER BY MODULENAME";

    private const string AliasesSql = "SELECT TABNAME FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TYPE = 'A' ORDER BY TABNAME";

    private const string TableTypeSql = "SELECT TYPE FROM SYSCAT.TABLES WHERE TABSCHEMA = @owner AND TABNAME = @name";

    private const string SequencesSql = "SELECT SEQNAME FROM SYSCAT.SEQUENCES WHERE SEQSCHEMA = @owner AND SEQTYPE = 'S' ORDER BY SEQNAME";

    private const string RoutinesSql = """
        SELECT ROUTINENAME, ROUTINETYPE FROM SYSCAT.ROUTINES
        WHERE ROUTINESCHEMA = @owner AND ROUTINETYPE IN ('F', 'P') AND ORIGIN IN ('Q', 'E', 'U')
        ORDER BY ROUTINENAME
        """;

    private const string ColumnsSql = """
        SELECT COLNAME, TYPENAME, LENGTH, SCALE, NULLS, KEYSEQ FROM SYSCAT.COLUMNS
        WHERE TABSCHEMA = @owner AND TABNAME = @name ORDER BY COLNO
        """;

    // Smallest unique index whose columns are all NOT NULL; only used when the table has no primary key.
    private const string RowKeySql = """
        SELECT cu.COLNAME FROM SYSCAT.INDEXCOLUSE cu
        WHERE cu.INDSCHEMA = @owner AND cu.INDNAME = (
            SELECT i.INDNAME FROM SYSCAT.INDEXES i
            WHERE i.TABSCHEMA = @owner2 AND i.TABNAME = @name AND i.UNIQUERULE = 'U' AND i.INDEXTYPE = 'REG'
              AND NOT EXISTS (
                  SELECT 1 FROM SYSCAT.INDEXCOLUSE x JOIN SYSCAT.COLUMNS c
                    ON c.TABSCHEMA = i.TABSCHEMA AND c.TABNAME = i.TABNAME AND c.COLNAME = x.COLNAME
                  WHERE x.INDSCHEMA = i.INDSCHEMA AND x.INDNAME = i.INDNAME AND c.NULLS = 'Y')
            ORDER BY i.COLCOUNT, i.INDNAME FETCH FIRST 1 ROW ONLY)
        ORDER BY cu.COLSEQ
        """;

    private const string IndexesSql = "SELECT INDNAME FROM SYSCAT.INDEXES WHERE TABSCHEMA = @owner AND TABNAME = @name ORDER BY INDNAME";

    private const string SchemaIndexesSql = """
        SELECT i.INDNAME, i.TABNAME, t.TYPE FROM SYSCAT.INDEXES i
        JOIN SYSCAT.TABLES t ON t.TABSCHEMA = i.TABSCHEMA AND t.TABNAME = i.TABNAME
        WHERE i.TABSCHEMA = @owner AND t.TYPE IN ('T', 'S')
        ORDER BY i.INDNAME, i.TABNAME
        """;

    private const string ForeignKeysSql = "SELECT CONSTNAME FROM SYSCAT.TABCONST WHERE TABSCHEMA = @owner AND TABNAME = @name AND TYPE = 'F'";

    private const string ConstraintsSql = """
        SELECT CONSTNAME FROM SYSCAT.TABCONST WHERE TABSCHEMA = @owner AND TABNAME = @name AND TYPE IN ('P', 'U', 'F', 'K')
        ORDER BY CASE TYPE WHEN 'P' THEN 0 WHEN 'U' THEN 1 WHEN 'K' THEN 2 ELSE 3 END, CONSTNAME
        """;

    private const string TriggersSql = "SELECT TRIGNAME FROM SYSCAT.TRIGGERS WHERE TABSCHEMA = @owner AND TABNAME = @name ORDER BY TRIGNAME";

    private const string SchemaTriggersSql = """
        SELECT g.TRIGNAME, g.TABNAME, t.TYPE FROM SYSCAT.TRIGGERS g
        JOIN SYSCAT.TABLES t ON t.TABSCHEMA = g.TABSCHEMA AND t.TABNAME = g.TABNAME
        WHERE g.TABSCHEMA = @owner AND t.TYPE <> 'V'
        ORDER BY g.TRIGNAME, g.TABNAME
        """;

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadTriggersAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var owner = container!.Parts[0];
        var triggers = await QueryAsync(
            connection, transaction, SchemaTriggersSql, r => (Name: r.GetString(0).Trim(), Table: r.GetString(1).Trim(), Type: r.GetString(2).Trim()),
            cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return triggers.Select(t => TriggerNode(
            RelationalObjectId.Create(t.Type == "S" ? DatabaseObjectKind.MaterializedView : DatabaseObjectKind.Table, owner, t.Table), t.Name, owner)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadChildrenAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId? parent,
        CancellationToken cancellationToken)
    {
        if (parent is null)
        {
            var schemas = await QueryAsync(connection, transaction, SchemasSql, r => r.GetString(0).Trim(), cancellationToken).ConfigureAwait(false);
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
        kind is DatabaseObjectKind.Index or DatabaseObjectKind.DataType or DatabaseObjectKind.Trigger or DatabaseObjectKind.Package or DatabaseObjectKind.Synonym && container is { Kind: DatabaseObjectKind.Schema, Parts.Count: 1 };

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
        var sql = kind switch
        {
            DatabaseObjectKind.Package => ModulesSql,
            DatabaseObjectKind.Synonym => AliasesSql,
            _ => TypesSql,
        };
        var names = await QueryAsync(connection, transaction, sql, r => r.GetString(0).Trim(), cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return names.Select(n => Node(RelationalObjectId.Create(kind, owner, n), n, container, owner)).ToArray();
    }

    protected override async Task<Result<IReadOnlyList<DatabaseObject>>> LoadIndexesAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId? container, CancellationToken cancellationToken)
    {
        var owner = container!.Parts[0];
        var indexes = await QueryAsync(
            connection, transaction, SchemaIndexesSql, r => (Name: r.GetString(0).Trim(), Table: r.GetString(1).Trim(), Type: r.GetString(2).Trim()),
            cancellationToken, ("owner", owner)).ConfigureAwait(false);
        return indexes.Select(i => IndexNode(
            RelationalObjectId.Create(i.Type == "S" ? DatabaseObjectKind.MaterializedView : DatabaseObjectKind.Table, owner, i.Table), i.Name, owner)).ToArray();
    }

    protected override async Task<Result<string>> GetCreateScriptCoreAsync(
        DbConnection connection,
        DbTransaction? transaction,
        RelationalObjectId id,
        CancellationToken cancellationToken)
    {
        var parts = id.Parts;
        switch ((id.Kind, parts.Count))
        {
            case (DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView, 2):
                return await TextOfAsync(
                    connection, transaction, "SELECT TEXT FROM SYSCAT.VIEWS WHERE VIEWSCHEMA = @owner AND VIEWNAME = @name", parts[0], parts[1], cancellationToken).ConfigureAwait(false);
            case (DatabaseObjectKind.Function or DatabaseObjectKind.Procedure, 2):
                return await TextOfAsync(
                    connection, transaction, "SELECT TEXT FROM SYSCAT.ROUTINES WHERE ROUTINESCHEMA = @owner AND ROUTINENAME = @name", parts[0], parts[1], cancellationToken).ConfigureAwait(false);
            case (DatabaseObjectKind.Trigger, 3):
                return await TextOfAsync(
                    connection, transaction, "SELECT TEXT FROM SYSCAT.TRIGGERS WHERE TRIGSCHEMA = @owner AND TRIGNAME = @name", parts[0], parts[2], cancellationToken).ConfigureAwait(false);
            case (DatabaseObjectKind.Table, 2):
                var type = (await QueryAsync(
                    connection, transaction, TableTypeSql, r => r.GetString(0).Trim(), cancellationToken, ("owner", parts[0]), ("name", parts[1])).ConfigureAwait(false)).FirstOrDefault();
                if (type == "N")
                {
                    return Provider.ScriptUnsupported("nickname");
                }

                return await TableScriptAsync(connection, transaction, parts[0], parts[1], cancellationToken).ConfigureAwait(false);
            default:
                return Provider.ScriptUnsupported(id.Kind.ToString());
        }
    }

    private async Task<Result<string>> TextOfAsync(
        DbConnection connection, DbTransaction? transaction, string sql, string owner, string name, CancellationToken cancellationToken)
    {
        var rows = await QueryAsync(
            connection, transaction, sql, r => Provider.ReadValue(r, 0)?.ToString(), cancellationToken, ("owner", owner), ("name", name)).ConfigureAwait(false);
        if (rows.Count > 1)
        {
            // Overloaded routines share the name: none of them is picked for the user.
            return Error.Conflict("admin.target_ambiguous", "The routine is overloaded.");
        }

        return rows.FirstOrDefault()?.Trim() is { Length: > 0 } text ? text : Provider.ObjectNotFound;
    }

    private async Task<Result<string>> TableScriptAsync(
        DbConnection connection, DbTransaction? transaction, string owner, string table, CancellationToken cancellationToken)
    {
        var columns = await QueryAsync(
            connection, transaction, ColumnsSql,
            r => (Name: r.GetString(0).Trim(), Type: Db2Types.Format(r.GetString(1), Int(r, 2), Int(r, 3)), Nullable: r.GetString(4).Trim() == "Y", Key: r.IsDBNull(5) ? 0 : Int(r, 5)),
            cancellationToken, ("owner", owner), ("name", table)).ConfigureAwait(false);
        if (columns.Count == 0)
        {
            return Provider.ObjectNotFound;
        }

        var text = new StringBuilder();
        text.Append("CREATE TABLE ").Append(Quote(owner)).Append('.').Append(Quote(table)).Append(" (").AppendLine();
        var lines = columns.Select(c => $"  {Quote(c.Name)} {c.Type}{(c.Nullable ? string.Empty : " NOT NULL")}").ToList();
        var key = columns.Where(c => c.Key > 0).OrderBy(c => c.Key).Select(c => Quote(c.Name)).ToArray();
        if (key.Length > 0)
        {
            lines.Add($"  PRIMARY KEY ({string.Join(", ", key)})");
        }

        text.AppendJoin("," + Environment.NewLine, lines).AppendLine().Append(')');
        return text.ToString();
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static int Int(DbDataReader reader, int ordinal) => Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private async Task<Result<IReadOnlyList<DatabaseObject>>> LoadSchemaAsync(
        DbConnection connection, DbTransaction? transaction, RelationalObjectId parent, CancellationToken cancellationToken)
    {
        var owner = parent.Parts[0];
        var items = new List<DatabaseObject>();

        async Task AddAsync(string sql, DatabaseObjectKind kind)
        {
            var names = await QueryAsync(connection, transaction, sql, r => r.GetString(0).Trim(), cancellationToken, ("owner", owner)).ConfigureAwait(false);
            items.AddRange(names.Select(n => Node(RelationalObjectId.Create(kind, owner, n), n, parent, owner)));
        }

        await AddAsync(TablesSql, DatabaseObjectKind.Table).ConfigureAwait(false);
        var nicknames = await QueryAsync(connection, transaction, NicknamesSql, r => r.GetString(0).Trim(), cancellationToken, ("owner", owner)).ConfigureAwait(false);
        items.AddRange(nicknames.Select(n => Foreign(Node(RelationalObjectId.Create(DatabaseObjectKind.Table, owner, n), n, parent, owner))));
        await AddAsync(ViewsSql, DatabaseObjectKind.View).ConfigureAwait(false);
        await AddAsync(MaterializedViewsSql, DatabaseObjectKind.MaterializedView).ConfigureAwait(false);
        await AddAsync(SequencesSql, DatabaseObjectKind.Sequence).ConfigureAwait(false);
        var routines = await QueryAsync(
            connection, transaction, RoutinesSql, r => (Name: r.GetString(0).Trim(), Type: r.GetString(1).Trim()), cancellationToken, ("owner", owner)).ConfigureAwait(false);
        items.AddRange(routines.Select(r =>
        {
            var kind = r.Type == "P" ? DatabaseObjectKind.Procedure : DatabaseObjectKind.Function;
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
            r => (Name: r.GetString(0).Trim(),
                Type: Db2Types.Format(r.GetString(1), Int(r, 2), Int(r, 3)),
                Nullable: r.GetString(4).Trim() == "Y",
                Pk: !r.IsDBNull(5) && Int(r, 5) > 0),
            cancellationToken, args).ConfigureAwait(false);
        var rowKey = parent.Kind == DatabaseObjectKind.Table && !columns.Any(c => c.Pk)
            ? new HashSet<string>(
                await QueryAsync(
                    connection, transaction, RowKeySql, r => r.GetString(0).Trim(), cancellationToken,
                    ("owner", owner), ("owner2", owner), ("name", table)).ConfigureAwait(false),
                StringComparer.Ordinal)
            : [];
        items.AddRange(columns.Select(c =>
            Node(RelationalObjectId.Create(DatabaseObjectKind.Column, owner, table, c.Name), c.Name, parent, owner, c.Type, c.Nullable, c.Pk, rowKey.Contains(c.Name))));

        if (parent.Kind == DatabaseObjectKind.View)
        {
            return items;
        }

        var indexes = await QueryAsync(connection, transaction, IndexesSql, r => r.GetString(0).Trim(), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(indexes.Select(n => IndexNode(parent, n, owner)));
        var constraints = await QueryAsync(connection, transaction, ConstraintsSql, r => r.GetString(0).Trim(), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(constraints.Select(n => Node(RelationalObjectId.Create(DatabaseObjectKind.Constraint, owner, table, n), n, parent, owner)));
        MarkForeignKeys(items, await QueryAsync(connection, transaction, ForeignKeysSql, r => r.GetString(0).Trim(), cancellationToken, args).ConfigureAwait(false));
        var triggers = await QueryAsync(connection, transaction, TriggersSql, r => r.GetString(0).Trim(), cancellationToken, args).ConfigureAwait(false);
        items.AddRange(triggers.Select(n => TriggerNode(parent, n, owner)));
        return items;
    }
}
