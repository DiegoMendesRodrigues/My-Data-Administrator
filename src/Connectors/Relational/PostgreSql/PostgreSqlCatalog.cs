using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>The catalog folders of PostgreSQL (ADR-MDA-071), from <c>pg_catalog</c>.</summary>
internal static class PostgreSqlCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.PostgreSql,
    [
        Database(
            CatalogFolderKind.Databases,
            """
            SELECT d.datname AS name, pg_get_userbyid(d.datdba) AS owner, pg_encoding_to_char(d.encoding) AS encoding,
                   d.datcollate AS collation, d.datallowconn AS allows_connections,
                   CASE WHEN has_database_privilege(d.datname, 'CONNECT') THEN pg_size_pretty(pg_database_size(d.datname)) END AS size,
                   shobj_description(d.oid, 'pg_database') AS comment,
                   'CREATE DATABASE ' || quote_ident(d.datname) || ' OWNER ' || quote_ident(pg_get_userbyid(d.datdba))
                       || ' ENCODING ' || quote_literal(pg_encoding_to_char(d.encoding)) || ';' AS definition
            FROM pg_database d WHERE NOT d.datistemplate ORDER BY d.datname
            """,
            Create(
                c => "CREATE DATABASE " + c.Q(c.Value("name"))
                    + (c.Value("owner") is { } owner ? " OWNER " + c.Q(owner) : string.Empty)
                    + " ENCODING " + c.L(c.Value("encoding"))
                    + (c.Value("template") is { } template ? " TEMPLATE " + c.Q(template) : string.Empty),
                Name(), OptionalName("owner"), Choice("encoding", "UTF8", "LATIN1", "SQL_ASCII"), OptionalName("template")),
            Drop(c => "DROP DATABASE " + c.Q(c.Item.Name))),

        Database(
            CatalogFolderKind.EventTriggers,
            """
            SELECT e.evtname AS name, e.evtevent AS event, pg_get_userbyid(e.evtowner) AS owner,
                   n.nspname || '.' || p.proname AS function, array_to_string(e.evttags, ', ') AS tags,
                   CASE e.evtenabled WHEN 'D' THEN 0 ELSE 1 END AS enabled,
                   'CREATE EVENT TRIGGER ' || quote_ident(e.evtname) || ' ON ' || e.evtevent
                       || COALESCE(' WHEN TAG IN (' || (SELECT string_agg(quote_literal(t), ', ') FROM unnest(e.evttags) AS t) || ')', '')
                       || ' EXECUTE PROCEDURE ' || quote_ident(n.nspname) || '.' || quote_ident(p.proname) || '();' AS definition
            FROM pg_event_trigger e
            JOIN pg_proc p ON p.oid = e.evtfoid
            JOIN pg_namespace n ON n.oid = p.pronamespace
            ORDER BY e.evtname
            """,
            Create(
                c => "CREATE EVENT TRIGGER " + c.Q(c.Value("name")) + " ON " + c.Value("event")
                    + " EXECUTE PROCEDURE " + c.Qualified(c.Value("function")!) + "()",
                Name(), Choice("event", "ddl_command_start", "ddl_command_end", "sql_drop", "table_rewrite"), Name("function")),
            On(CatalogActionKind.Enable, c => "ALTER EVENT TRIGGER " + c.Q(c.Item.Name) + " ENABLE"),
            On(CatalogActionKind.Disable, c => "ALTER EVENT TRIGGER " + c.Q(c.Item.Name) + " DISABLE"),
            Drop(c => "DROP EVENT TRIGGER " + c.Q(c.Item.Name))),

        Database(
            CatalogFolderKind.Publications,
            """
            SELECT p.pubname AS name, pg_get_userbyid(p.pubowner) AS owner, p.puballtables AS all_tables,
                   p.pubinsert AS inserts, p.pubupdate AS updates, p.pubdelete AS deletes,
                   (SELECT string_agg(t.schemaname || '.' || t.tablename, ', ') FROM pg_publication_tables t WHERE t.pubname = p.pubname) AS tables,
                   'CREATE PUBLICATION ' || quote_ident(p.pubname) || CASE WHEN p.puballtables THEN ' FOR ALL TABLES'
                       ELSE COALESCE(' FOR TABLE ' || (SELECT string_agg(quote_ident(t.schemaname) || '.' || quote_ident(t.tablename), ', ')
                           FROM pg_publication_tables t WHERE t.pubname = p.pubname), '') END || ';' AS definition
            FROM pg_publication p ORDER BY p.pubname
            """,
            Create(
                c => "CREATE PUBLICATION " + c.Q(c.Value("name"))
                    + (c.Flag("all_tables") ? " FOR ALL TABLES" : c.Value("tables") is null ? string.Empty : " FOR TABLE " + c.Names("tables")),
                Name(),
                new CatalogParameter("all_tables", CatalogParameterType.Boolean, Required: false, Default: "false"),
                new CatalogParameter("tables", CatalogParameterType.IdentifierList, Required: false)),
            Drop(c => "DROP PUBLICATION " + c.Q(c.Item.Name))),

        // The connection string of a subscription has its password: it is never read.
        Database(
            CatalogFolderKind.Subscriptions,
            """
            SELECT s.subname AS name, pg_get_userbyid(s.subowner) AS owner, CASE WHEN s.subenabled THEN 1 ELSE 0 END AS enabled,
                   array_to_string(s.subpublications, ', ') AS publications, s.subslotname AS slot_name,
                   'CREATE SUBSCRIPTION ' || quote_ident(s.subname) || ' CONNECTION ''********'' PUBLICATION '
                       || (SELECT string_agg(quote_ident(x), ', ') FROM unnest(s.subpublications) AS x) || ';' AS definition
            FROM pg_subscription s
            WHERE s.subdbid = (SELECT oid FROM pg_database WHERE datname = current_database())
            ORDER BY s.subname
            """,
            Create(
                c => "CREATE SUBSCRIPTION " + c.Q(c.Value("name")) + " CONNECTION " + c.L(ConnectionString(c))
                    + " PUBLICATION " + c.Names("publications"),
                Name(),
                new CatalogParameter("host", CatalogParameterType.Text),
                new CatalogParameter("port", CatalogParameterType.Integer, Default: "5432"),
                new CatalogParameter("database", CatalogParameterType.Text),
                new CatalogParameter("user", CatalogParameterType.Text),
                new CatalogParameter("password", CatalogParameterType.Secret),
                new CatalogParameter("publications", CatalogParameterType.IdentifierList)),
            On(CatalogActionKind.Enable, c => "ALTER SUBSCRIPTION " + c.Q(c.Item.Name) + " ENABLE"),
            On(CatalogActionKind.Disable, c => "ALTER SUBSCRIPTION " + c.Q(c.Item.Name) + " DISABLE"),
            On(CatalogActionKind.Refresh, c => "ALTER SUBSCRIPTION " + c.Q(c.Item.Name) + " REFRESH PUBLICATION"),
            Drop(c => "DROP SUBSCRIPTION " + c.Q(c.Item.Name))),

        Database(
            CatalogFolderKind.Extensions,
            """
            SELECT e.extname AS name, e.extversion AS version, a.default_version AS available_version, n.nspname AS schema,
                   obj_description(e.oid, 'pg_extension') AS comment,
                   'CREATE EXTENSION ' || quote_ident(e.extname) || ' SCHEMA ' || quote_ident(n.nspname)
                       || ' VERSION ' || quote_literal(e.extversion) || ';' AS definition
            FROM pg_extension e
            JOIN pg_namespace n ON n.oid = e.extnamespace
            LEFT JOIN pg_available_extensions a ON a.name = e.extname
            ORDER BY e.extname
            """,
            On(CatalogActionKind.Update, c => "ALTER EXTENSION " + c.Q(c.Item.Name) + " UPDATE"),
            Drop(c => "DROP EXTENSION " + c.Q(c.Item.Name))),

        Database(
            CatalogFolderKind.Tablespaces,
            """
            SELECT t.spcname AS name, pg_get_userbyid(t.spcowner) AS owner, pg_tablespace_location(t.oid) AS location,
                   'CREATE TABLESPACE ' || quote_ident(t.spcname) || ' OWNER ' || quote_ident(pg_get_userbyid(t.spcowner))
                       || ' LOCATION ' || quote_literal(pg_tablespace_location(t.oid)) || ';' AS definition
            FROM pg_tablespace t ORDER BY t.spcname
            """,
            Create(
                c => "CREATE TABLESPACE " + c.Q(c.Value("name"))
                    + (c.Value("owner") is { } owner ? " OWNER " + c.Q(owner) : string.Empty)
                    + " LOCATION " + c.L(c.Value("location")),
                Name(), OptionalName("owner"), new CatalogParameter("location", CatalogParameterType.Text)),
            Drop(c => "DROP TABLESPACE " + c.Q(c.Item.Name))),

        Administer(
            CatalogFolderKind.ServerJobs,
            """
            SELECT jobid::text AS item_key, COALESCE(jobname, jobid::text) AS name, schedule, command, database, username AS owner,
                   CASE WHEN active THEN 1 ELSE 0 END AS enabled
            FROM cron.job ORDER BY jobid
            """,
            On(CatalogActionKind.Enable, c => $"DO $$ BEGIN PERFORM cron.alter_job(job_id := {c.Number("item_key")}, active := true); END $$"),
            On(CatalogActionKind.Disable, c => $"DO $$ BEGIN PERFORM cron.alter_job(job_id := {c.Number("item_key")}, active := false); END $$"),
            Drop(c => $"DO $$ BEGIN PERFORM cron.unschedule({c.Number("item_key")}::bigint); END $$")) with
        {
            GuardSql = "SELECT 1 AS present WHERE to_regclass('cron.job') IS NOT NULL",
        },

        Info(CatalogFolderKind.AccessMethods,
            "SELECT amname AS name, CASE amtype WHEN 'i' THEN 'index' ELSE 'table' END AS type, amhandler::text AS handler FROM pg_am ORDER BY amname"),
        Info(CatalogFolderKind.Encodings,
            "SELECT pg_encoding_to_char(i) AS name, i AS id FROM generate_series(0, 41) AS i WHERE pg_encoding_to_char(i) <> '' ORDER BY 1"),
        Info(CatalogFolderKind.Collations,
            """
            SELECT n.nspname || '.' || c.collname || '/' || c.collencoding AS item_key, n.nspname || '.' || c.collname AS name,
                   CASE c.collprovider WHEN 'i' THEN 'icu' WHEN 'c' THEN 'libc' ELSE 'default' END AS provider,
                   c.collcollate AS collation, pg_encoding_to_char(c.collencoding) AS encoding
            FROM pg_collation c JOIN pg_namespace n ON n.oid = c.collnamespace ORDER BY 2
            """),
        Info(CatalogFolderKind.Languages,
            "SELECT lanname AS name, lanpltrusted AS trusted, lanispl AS procedural, pg_get_userbyid(lanowner) AS owner FROM pg_language ORDER BY lanname"),
        Info(CatalogFolderKind.AvailableExtensions,
            "SELECT name, default_version AS version, comment FROM pg_available_extensions WHERE installed_version IS NULL ORDER BY name",
            On(CatalogActionKind.Install,
                c => "CREATE EXTENSION " + c.Q(c.Item.Name) + (c.Value("schema") is { } schema ? " SCHEMA " + c.Q(schema) : string.Empty),
                OptionalName("schema"))),
        Info(CatalogFolderKind.Settings,
            "SELECT name, setting AS value, unit, category, context, short_desc AS description FROM pg_settings ORDER BY name"),
    ]);

    // libpq quoting: each value between quotes, with backslash and quote escaped.
    private static string ConnectionString(CatalogScriptContext c)
    {
        static string V(string? value) => "'" + (value ?? string.Empty).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";
        return $"host={V(c.Value("host"))} port={V(c.Value("port"))} dbname={V(c.Value("database"))} user={V(c.Value("user"))} password={V(c.Value("password"))}";
    }
}
