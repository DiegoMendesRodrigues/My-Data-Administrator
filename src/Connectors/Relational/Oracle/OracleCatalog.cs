using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>The catalog folders of Oracle (ADR-MDA-071), from the data dictionary; some need a privilege the user may lack.</summary>
internal static class OracleCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.Oracle,
    [
        // Pluggable databases (ADR-MDA-092): only the root of a container database lists them. Opening, closing and dropping
        // need a connection AS SYSDBA, which the connector does not offer (ADR-MDA-032): those statements are only copied.
        Database(
            CatalogFolderKind.Databases,
            "SELECT name AS \"name\", open_mode, con_id, CASE WHEN open_mode = 'MOUNTED' THEN 0 ELSE 1 END AS \"enabled\" FROM v$pdbs WHERE name <> 'PDB$SEED' ORDER BY name",
            Create(
                c => "CREATE PLUGGABLE DATABASE " + c.Q(c.Value("name")) + " ADMIN USER " + c.Q(c.Value("admin_user")) + " IDENTIFIED BY " + c.Q(c.Value("admin_password"))
                    + (c.Value("create_file_dest") is { } destination ? " CREATE_FILE_DEST = " + c.L(destination) : string.Empty),
                Name(),
                Name("admin_user"),
                new CatalogParameter("admin_password", CatalogParameterType.Secret) { Pattern = "[^\"]+" },
                new CatalogParameter("create_file_dest", CatalogParameterType.Text, Required: false)),
            CopyOnly(On(CatalogActionKind.Enable, c => "ALTER PLUGGABLE DATABASE " + c.Q(c.Item.Name) + " OPEN")),
            CopyOnly(On(CatalogActionKind.Disable, c => "ALTER PLUGGABLE DATABASE " + c.Q(c.Item.Name) + " CLOSE IMMEDIATE")),
            CopyOnly(Drop(c => "DROP PLUGGABLE DATABASE " + c.Q(c.Item.Name) + " INCLUDING DATAFILES")))
        with { GuardSql = "SELECT 1 FROM dual WHERE SYS_CONTEXT('USERENV', 'CON_NAME') = 'CDB$ROOT'" },
        Database(CatalogFolderKind.Tablespaces,
            "SELECT tablespace_name AS \"name\", status, contents, block_size FROM user_tablespaces ORDER BY 1"),
        Database(CatalogFolderKind.LinkedServers,
            "SELECT owner || '.' || db_link AS \"name\", owner, username, host, created FROM all_db_links ORDER BY 1"),
        Database(CatalogFolderKind.Directories,
            "SELECT directory_name AS \"name\", directory_path AS location FROM all_directories ORDER BY 1"),
        Database(
            CatalogFolderKind.EventTriggers,
            """
            SELECT owner || '.' || trigger_name AS "name", owner AS trigger_owner, trigger_name, triggering_event, base_object_type,
                   CASE status WHEN 'ENABLED' THEN 1 ELSE 0 END AS "enabled"
            FROM all_triggers WHERE TRIM(base_object_type) IN ('DATABASE', 'SCHEMA') ORDER BY 1
            """,
            On(CatalogActionKind.Enable, c => "ALTER TRIGGER " + Trigger(c) + " ENABLE"),
            On(CatalogActionKind.Disable, c => "ALTER TRIGGER " + Trigger(c) + " DISABLE"),
            Drop(c => "DROP TRIGGER " + Trigger(c))),

        Administer(
            CatalogFolderKind.ServerJobs,
            """
            SELECT owner || '.' || job_name AS "name", owner AS job_owner, job_name, CASE enabled WHEN 'TRUE' THEN 1 ELSE 0 END AS "enabled",
                   state, job_type, job_action, repeat_interval
            FROM all_scheduler_jobs ORDER BY 1
            """,
            On(CatalogActionKind.Enable, c => "BEGIN DBMS_SCHEDULER.ENABLE(" + c.L(Job(c)) + "); END;"),
            On(CatalogActionKind.Disable, c => "BEGIN DBMS_SCHEDULER.DISABLE(" + c.L(Job(c)) + "); END;")),

        Info(CatalogFolderKind.Settings, "SELECT parameter AS \"name\", value AS \"VALUE\" FROM nls_database_parameters ORDER BY 1"),
        Info(CatalogFolderKind.Options, "SELECT parameter AS \"name\", value AS \"VALUE\" FROM v$option ORDER BY 1"),
        Info(CatalogFolderKind.CharacterSets, "SELECT value AS \"name\" FROM v$nls_valid_values WHERE parameter = 'CHARACTERSET' ORDER BY 1"),
    ]);

    private static string Trigger(CatalogScriptContext c) => c.Q(c.Item.Property("trigger_owner")) + "." + c.Q(c.Item.Property("trigger_name"));

    private static string Job(CatalogScriptContext c) => c.Q(c.Item.Property("job_owner")) + "." + c.Q(c.Item.Property("job_name"));
}
