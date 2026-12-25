using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>The catalog folders of SQL Server (ADR-MDA-071), from the system views.</summary>
internal static class SqlServerCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.SqlServer,
    [
        Database(
            CatalogFolderKind.Databases,
            """
            SELECT name, SUSER_SNAME(owner_sid) AS owner, collation_name AS collation, state_desc AS state,
                   recovery_model_desc AS recovery_model, compatibility_level, create_date AS created
            FROM sys.databases ORDER BY name
            """,
            Create(c => "CREATE DATABASE " + c.Q(c.Value("name")), Name()),
            Drop(c => "DROP DATABASE " + c.Q(c.Item.Name))),

        Database(
            CatalogFolderKind.EventTriggers,
            """
            SELECT t.name, t.type_desc AS type, CASE WHEN t.is_disabled = 1 THEN 0 ELSE 1 END AS enabled,
                   t.create_date AS created, m.definition
            FROM sys.triggers t LEFT JOIN sys.sql_modules m ON m.object_id = t.object_id
            WHERE t.parent_class = 0 ORDER BY t.name
            """,
            On(CatalogActionKind.Enable, c => "ENABLE TRIGGER " + c.Q(c.Item.Name) + " ON DATABASE"),
            On(CatalogActionKind.Disable, c => "DISABLE TRIGGER " + c.Q(c.Item.Name) + " ON DATABASE"),
            Drop(c => "DROP TRIGGER " + c.Q(c.Item.Name) + " ON DATABASE")),

        Database(CatalogFolderKind.Publications, "SELECT name, description, status FROM dbo.syspublications ORDER BY name") with
        {
            GuardSql = "SELECT 1 AS present WHERE OBJECT_ID('dbo.syspublications') IS NOT NULL",
        },
        Database(CatalogFolderKind.Subscriptions,
            "SELECT DISTINCT srvname + '/' + dest_db AS name, srvname AS server, dest_db AS destination_database, status FROM dbo.syssubscriptions ORDER BY 1") with
        {
            GuardSql = "SELECT 1 AS present WHERE OBJECT_ID('dbo.syssubscriptions') IS NOT NULL",
        },

        Database(
            CatalogFolderKind.Assemblies,
            "SELECT name, permission_set_desc AS permission_set, create_date AS created, clr_name FROM sys.assemblies WHERE is_user_defined = 1 ORDER BY name",
            Drop(c => "DROP ASSEMBLY " + c.Q(c.Item.Name))),

        Database(CatalogFolderKind.FileGroups,
            """
            SELECT f.name, g.name AS filegroup, f.type_desc AS type, f.physical_name AS location, CAST(f.size AS bigint) * 8 / 1024 AS size_mb
            FROM sys.database_files f LEFT JOIN sys.filegroups g ON g.data_space_id = f.data_space_id ORDER BY f.file_id
            """),
        Database(CatalogFolderKind.LinkedServers, "SELECT name, product, provider, data_source FROM sys.servers WHERE is_linked = 1 ORDER BY name"),

        Administer(
            CatalogFolderKind.ServerJobs,
            "SELECT CONVERT(nvarchar(36), job_id) AS item_key, name, enabled, description, date_created AS created FROM msdb.dbo.sysjobs ORDER BY name",
            On(CatalogActionKind.Enable, c => "EXEC msdb.dbo.sp_update_job @job_id = " + c.L(c.Item.Key) + ", @enabled = 1"),
            On(CatalogActionKind.Disable, c => "EXEC msdb.dbo.sp_update_job @job_id = " + c.L(c.Item.Key) + ", @enabled = 0")) with
        {
            GuardSql = "SELECT 1 AS present WHERE OBJECT_ID('msdb.dbo.sysjobs') IS NOT NULL",
        },

        Info(CatalogFolderKind.Collations, "SELECT name, description FROM sys.fn_helpcollations() ORDER BY name"),
        Info(CatalogFolderKind.Languages, "SELECT name, alias, lcid FROM sys.syslanguages ORDER BY name"),
        Info(CatalogFolderKind.Settings,
            "SELECT name, CONVERT(nvarchar(200), value_in_use) AS value, description FROM sys.configurations ORDER BY name"),
        Info(CatalogFolderKind.ServerProperties,
            """
            SELECT p AS name, CONVERT(nvarchar(400), SERVERPROPERTY(p)) AS value
            FROM (VALUES ('ProductVersion'), ('ProductLevel'), ('Edition'), ('EngineEdition'), ('MachineName'), ('ServerName'),
                         ('Collation'), ('IsClustered'), ('IsHadrEnabled'), ('IsFullTextInstalled')) AS v(p)
            """),
    ]);
}
