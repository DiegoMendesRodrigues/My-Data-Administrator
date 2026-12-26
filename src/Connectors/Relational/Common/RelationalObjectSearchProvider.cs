using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Which catalog the search of objects reads.</summary>
public enum SearchFlavor
{
    /// <summary>SQLite.</summary>
    Sqlite,

    /// <summary>PostgreSQL and the services that speak its protocol.</summary>
    PostgreSql,

    /// <summary>SQL Server and Azure SQL.</summary>
    SqlServer,

    /// <summary>MySQL and MariaDB.</summary>
    MySql,

    /// <summary>DuckDB.</summary>
    DuckDb,

    /// <summary>Oracle.</summary>
    Oracle,

    /// <summary>Firebird.</summary>
    Firebird,
}

/// <summary>
/// The search of objects over the catalog of each dialect (ADR-MDA-074): one command per kind, so that one the user may not read
/// does not hide the others. The term is always a parameter.
/// </summary>
public sealed class RelationalObjectSearchProvider(SearchFlavor flavor) : IObjectSearchProvider
{
    private const string PostgreSqlSchemas = "n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg!_%' ESCAPE '!'";

    private const string OracleOwners = "NOT IN (SELECT username FROM all_users WHERE oracle_maintained = 'Y')";

    private BrowseDialect Dialect => flavor switch
    {
        SearchFlavor.Sqlite => BrowseDialect.Sqlite,
        SearchFlavor.PostgreSql => BrowseDialect.PostgreSql,
        SearchFlavor.SqlServer => BrowseDialect.SqlServer,
        SearchFlavor.MySql => BrowseDialect.MySql,
        SearchFlavor.DuckDb => BrowseDialect.DuckDb,
        SearchFlavor.Oracle => BrowseDialect.Oracle,
        _ => BrowseDialect.Firebird,
    };

    /// <inheritdoc />
    public IReadOnlyList<ObjectSearchStep> BuildSteps(ObjectSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var steps = new List<ObjectSearchStep>();
        foreach (var kind in Enum.GetValues<FoundObjectKind>().Where(query.Kinds.Contains))
        {
            var match = new Match(Dialect, query);
            if (Sql(kind, match) is { } sql)
            {
                steps.Add(new ObjectSearchStep(kind, new DatabaseCommand(sql, match.Parameters, null, IsReadOnlyIntent: true)));
            }
        }

        return steps;
    }

    /// <inheritdoc />
    public DatabaseCommand? BuildRowEstimate()
    {
        var sql = flavor switch
        {
            SearchFlavor.PostgreSql => $"""
                SELECT n.nspname, c.relname, c.reltuples::bigint FROM pg_catalog.pg_class c
                JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                WHERE c.relkind IN ('r', 'p') AND c.reltuples >= 0 AND {PostgreSqlSchemas}
                """,
            SearchFlavor.SqlServer => """
                SELECT s.name, t.name, SUM(p.rows) FROM sys.tables t
                JOIN sys.schemas s ON s.schema_id = t.schema_id
                JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
                GROUP BY s.name, t.name
                """,
            SearchFlavor.MySql => "SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_ROWS FROM information_schema.TABLES WHERE TABLE_TYPE <> 'VIEW'",
            SearchFlavor.DuckDb => "SELECT schema_name, table_name, estimated_size FROM duckdb_tables() WHERE database_name = current_database()",
            SearchFlavor.Oracle => $"SELECT owner, table_name, num_rows FROM all_tables WHERE owner {OracleOwners}",
            _ => null,
        };
        return sql is null ? null : new DatabaseCommand(sql, new Dictionary<string, object?>(), null, IsReadOnlyIntent: true);
    }

    // Each command returns schema, table, name, in_definition. Null: the database has no object of the kind.
    private string? Sql(FoundObjectKind kind, Match m) => flavor switch
    {
        SearchFlavor.Sqlite => Sqlite(kind, m),
        SearchFlavor.PostgreSql => PostgreSql(kind, m),
        SearchFlavor.SqlServer => SqlServer(kind, m),
        SearchFlavor.MySql => MySql(kind, m),
        SearchFlavor.DuckDb => DuckDb(kind, m),
        SearchFlavor.Oracle => Oracle(kind, m),
        _ => Firebird(kind, m),
    };

    private static string Select(string schema, string table, string name, string from, string filter, Match m, string? definition = null) =>
        $"SELECT {schema}, {table}, {name}, {m.Flag(name, definition)} FROM {from} WHERE {filter} AND {m.Where(name, definition)} ORDER BY 1, 2, 3";

    private static string? Sqlite(FoundObjectKind kind, Match m) => kind switch
    {
        FoundObjectKind.Table => Select("NULL", "NULL", "name", "sqlite_master", "type = 'table' AND name NOT LIKE 'sqlite!_%' ESCAPE '!'", m),
        FoundObjectKind.View => Select("NULL", "NULL", "name", "sqlite_master", "type = 'view'", m, "sql"),
        FoundObjectKind.Column => Select(
            "NULL", "o.name", "c.name", "sqlite_master o, pragma_table_info(o.name) c",
            "o.type IN ('table', 'view') AND o.name NOT LIKE 'sqlite!_%' ESCAPE '!'", m),
        FoundObjectKind.Index => Select("NULL", "tbl_name", "name", "sqlite_master", "type = 'index' AND name NOT LIKE 'sqlite!_%' ESCAPE '!'", m),
        FoundObjectKind.Trigger => Select("NULL", "tbl_name", "name", "sqlite_master", "type = 'trigger'", m, "sql"),
        _ => null,
    };

    private static string? PostgreSql(FoundObjectKind kind, Match m)
    {
        const string relations = "pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace";
        return kind switch
        {
            FoundObjectKind.Table => Select("n.nspname", "CAST(NULL AS text)", "c.relname", relations, "c.relkind IN ('r', 'p', 'f') AND " + PostgreSqlSchemas, m),
            FoundObjectKind.View => Select(
                "n.nspname", "CAST(NULL AS text)", "c.relname", relations, "c.relkind IN ('v', 'm') AND " + PostgreSqlSchemas, m,
                "pg_catalog.pg_get_viewdef(c.oid)"),
            FoundObjectKind.Column => Select(
                "n.nspname", "c.relname", "a.attname", relations + " JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid",
                "a.attnum > 0 AND NOT a.attisdropped AND c.relkind IN ('r', 'p', 'f', 'v', 'm') AND " + PostgreSqlSchemas, m),

            // The name shown carries the arguments, as in the explorer; the term is looked for in the name alone.
            FoundObjectKind.Routine => $"""
                SELECT n.nspname, CAST(NULL AS text), p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')',
                       {m.Flag("p.proname", "p.prosrc")}
                FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
                WHERE p.prokind IN ('f', 'p') AND {PostgreSqlSchemas} AND {m.Where("p.proname", "p.prosrc")}
                ORDER BY 1, 3
                """,
            FoundObjectKind.Index => Select(
                "n.nspname", "t.relname", "c.relname",
                relations + " JOIN pg_catalog.pg_index i ON i.indexrelid = c.oid JOIN pg_catalog.pg_class t ON t.oid = i.indrelid",
                PostgreSqlSchemas, m),
            FoundObjectKind.Trigger => Select(
                "n.nspname", "c.relname", "g.tgname", relations + " JOIN pg_catalog.pg_trigger g ON g.tgrelid = c.oid",
                "NOT g.tgisinternal AND " + PostgreSqlSchemas, m, "pg_catalog.pg_get_triggerdef(g.oid)"),
            _ => null,
        };
    }

    private static string? SqlServer(FoundObjectKind kind, Match m)
    {
        const string objects = "sys.objects o JOIN sys.schemas s ON s.schema_id = o.schema_id";
        const string user = "o.is_ms_shipped = 0";
        return kind switch
        {
            FoundObjectKind.Table => Select("s.name", "NULL", "o.name", objects, "o.type = 'U' AND " + user, m),
            FoundObjectKind.View => Select("s.name", "NULL", "o.name", objects, "o.type = 'V' AND " + user, m, "OBJECT_DEFINITION(o.object_id)"),
            FoundObjectKind.Column => Select(
                "s.name", "o.name", "c.name", objects + " JOIN sys.columns c ON c.object_id = o.object_id", "o.type IN ('U', 'V') AND " + user, m),
            FoundObjectKind.Routine => Select(
                "s.name", "NULL", "o.name", objects, "o.type IN ('P', 'FN', 'IF', 'TF', 'PC', 'FS', 'FT') AND " + user, m, "OBJECT_DEFINITION(o.object_id)"),
            FoundObjectKind.Index => Select(
                "s.name", "o.name", "i.name", objects + " JOIN sys.indexes i ON i.object_id = o.object_id", "i.name IS NOT NULL AND " + user, m),
            FoundObjectKind.Trigger => Select(
                "s.name", "o.name", "g.name", objects + " JOIN sys.triggers g ON g.parent_id = o.object_id", user, m, "OBJECT_DEFINITION(g.object_id)"),
            _ => null,
        };
    }

    // The database of the session; with none, every database that is not of the server itself.
    private static string MySqlSchema(string column) =>
        $"({column} = DATABASE() OR (DATABASE() IS NULL AND {column} NOT IN ('mysql', 'information_schema', 'performance_schema', 'sys')))";

    private static string? MySql(FoundObjectKind kind, Match m) => kind switch
    {
        FoundObjectKind.Table => Select(
            "TABLE_SCHEMA", "NULL", "TABLE_NAME", "information_schema.TABLES", "TABLE_TYPE NOT IN ('VIEW', 'SEQUENCE') AND " + MySqlSchema("TABLE_SCHEMA"), m),
        FoundObjectKind.View => Select(
            "TABLE_SCHEMA", "NULL", "TABLE_NAME", "information_schema.VIEWS", MySqlSchema("TABLE_SCHEMA"), m, "VIEW_DEFINITION"),
        FoundObjectKind.Column => Select("TABLE_SCHEMA", "TABLE_NAME", "COLUMN_NAME", "information_schema.COLUMNS", MySqlSchema("TABLE_SCHEMA"), m),
        FoundObjectKind.Routine => Select(
            "ROUTINE_SCHEMA", "NULL", "ROUTINE_NAME", "information_schema.ROUTINES", MySqlSchema("ROUTINE_SCHEMA"), m, "ROUTINE_DEFINITION"),

        // One line per index: an index of several columns has a line for each.
        FoundObjectKind.Index => Select(
            "TABLE_SCHEMA", "TABLE_NAME", "INDEX_NAME", "information_schema.STATISTICS", "SEQ_IN_INDEX = 1 AND " + MySqlSchema("TABLE_SCHEMA"), m),
        FoundObjectKind.Trigger => Select(
            "TRIGGER_SCHEMA", "EVENT_OBJECT_TABLE", "TRIGGER_NAME", "information_schema.TRIGGERS", MySqlSchema("TRIGGER_SCHEMA"), m, "ACTION_STATEMENT"),
        _ => null,
    };

    private static string? DuckDb(FoundObjectKind kind, Match m)
    {
        const string here = "database_name = current_database() AND NOT internal";
        return kind switch
        {
            FoundObjectKind.Table => Select("schema_name", "NULL", "table_name", "duckdb_tables()", here, m),
            FoundObjectKind.View => Select("schema_name", "NULL", "view_name", "duckdb_views()", here, m, "sql"),
            FoundObjectKind.Column => Select("schema_name", "table_name", "column_name", "duckdb_columns()", here, m),
            FoundObjectKind.Routine => Select(
                "schema_name", "NULL", "function_name", "duckdb_functions()", here + " AND function_type IN ('macro', 'table_macro')", m, "macro_definition"),
            FoundObjectKind.Index => Select("schema_name", "table_name", "index_name", "duckdb_indexes()", "database_name = current_database()", m),
            _ => null,
        };
    }

    private static string? Oracle(FoundObjectKind kind, Match m)
    {
        const string none = "CAST(NULL AS VARCHAR2(128))";

        // The text of routines and triggers is kept line by line.
        string Source(string types) =>
            $"SELECT o.owner, {none}, o.object_name, CASE WHEN {m.Like("o.object_name")} THEN 0 ELSE 1 END FROM all_objects o "
            + $"WHERE o.object_type IN ({types}) AND o.owner {OracleOwners} AND ({m.Like("o.object_name")}"
            + (m.Definitions
                ? $" OR EXISTS (SELECT 1 FROM all_source x WHERE x.owner = o.owner AND x.name = o.object_name AND x.type = o.object_type AND {m.Like("x.text")})"
                : string.Empty)
            + ") ORDER BY 1, 3";

        return kind switch
        {
            FoundObjectKind.Table => Select("owner", none, "table_name", "all_tables", "owner " + OracleOwners, m),
            FoundObjectKind.View => Select("owner", none, "view_name", "all_views", "owner " + OracleOwners, m, "text_vc"),
            FoundObjectKind.Column => Select("owner", "table_name", "column_name", "all_tab_columns", "owner " + OracleOwners, m),
            FoundObjectKind.Routine => Source("'PROCEDURE', 'FUNCTION', 'PACKAGE'"),
            FoundObjectKind.Index => Select("owner", "table_name", "index_name", "all_indexes", "owner " + OracleOwners, m),
            FoundObjectKind.Trigger => Source("'TRIGGER'"),
            _ => null,
        };
    }

    private static string? Firebird(FoundObjectKind kind, Match m)
    {
        const string none = "CAST(NULL AS VARCHAR(63))";
        const string user = "COALESCE(r.RDB$SYSTEM_FLAG, 0) = 0";
        return kind switch
        {
            FoundObjectKind.Table => Select(none, none, "TRIM(r.RDB$RELATION_NAME)", "RDB$RELATIONS r", user + " AND r.RDB$VIEW_BLR IS NULL", m),
            FoundObjectKind.View => Select(
                none, none, "TRIM(r.RDB$RELATION_NAME)", "RDB$RELATIONS r", user + " AND r.RDB$VIEW_BLR IS NOT NULL", m, "r.RDB$VIEW_SOURCE"),
            FoundObjectKind.Column => Select(
                none, "TRIM(r.RDB$RELATION_NAME)", "TRIM(f.RDB$FIELD_NAME)",
                "RDB$RELATIONS r JOIN RDB$RELATION_FIELDS f ON f.RDB$RELATION_NAME = r.RDB$RELATION_NAME", user, m),
            FoundObjectKind.Routine => $"""
                SELECT {none}, {none}, TRIM(p.RDB$PROCEDURE_NAME), {m.Flag("TRIM(p.RDB$PROCEDURE_NAME)", "p.RDB$PROCEDURE_SOURCE")}
                FROM RDB$PROCEDURES p WHERE COALESCE(p.RDB$SYSTEM_FLAG, 0) = 0 AND {m.Where("TRIM(p.RDB$PROCEDURE_NAME)", "p.RDB$PROCEDURE_SOURCE")}
                UNION ALL
                SELECT {none}, {none}, TRIM(f.RDB$FUNCTION_NAME), {m.Flag("TRIM(f.RDB$FUNCTION_NAME)", "f.RDB$FUNCTION_SOURCE")}
                FROM RDB$FUNCTIONS f WHERE COALESCE(f.RDB$SYSTEM_FLAG, 0) = 0 AND {m.Where("TRIM(f.RDB$FUNCTION_NAME)", "f.RDB$FUNCTION_SOURCE")}
                ORDER BY 3
                """,
            FoundObjectKind.Index => Select(
                none, "TRIM(r.RDB$RELATION_NAME)", "TRIM(r.RDB$INDEX_NAME)", "RDB$INDICES r", user, m),
            FoundObjectKind.Trigger => Select(
                none, "TRIM(r.RDB$RELATION_NAME)", "TRIM(r.RDB$TRIGGER_NAME)", "RDB$TRIGGERS r", user, m, "r.RDB$TRIGGER_SOURCE"),
            _ => null,
        };
    }

    // Writes the comparisons of one command; each gets a parameter of its own, which every driver takes.
    private sealed class Match(BrowseDialect dialect, ObjectSearchQuery query)
    {
        private readonly string _pattern = "%" + RelationalBrowseBuilder.EscapeLike(query.Term, dialect) + "%";

        public Dictionary<string, object?> Parameters { get; } = [];

        public bool Definitions => query.Definitions;

        public string Like(string expression)
        {
            var name = "p" + Parameters.Count.ToString(CultureInfo.InvariantCulture);
            Parameters[name] = _pattern;
            return $"LOWER({expression}) LIKE LOWER({dialect.ParameterPrefix}{name}) ESCAPE '!'";
        }

        public string Where(string name, string? definition) =>
            Definitions && definition is not null ? $"({Like(name)} OR {Like(definition)})" : Like(name);

        public string Flag(string name, string? definition) =>
            Definitions && definition is not null ? $"CASE WHEN {Like(name)} THEN 0 ELSE 1 END" : "0";
    }
}
