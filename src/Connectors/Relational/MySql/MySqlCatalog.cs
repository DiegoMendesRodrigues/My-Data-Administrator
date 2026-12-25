using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>The catalog folders of MySQL, MariaDB and SingleStore (ADR-MDA-071), from <c>information_schema</c>.</summary>
internal static class MySqlCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor, bool mariaDb)
    {
        var variables = mariaDb ? "information_schema" : "performance_schema";
        // MariaDB renamed the view and, in newer versions, dropped space_type.
        var tablespaces = mariaDb
            ? "SELECT name, page_size, file_size FROM information_schema.innodb_sys_tablespaces ORDER BY name"
            : "SELECT name, space_type, file_size FROM information_schema.innodb_tablespaces ORDER BY name";
        return new RelationalCatalogProvider(executor, BrowseDialect.MySql,
        [
            Database(
                CatalogFolderKind.Databases,
                "SELECT schema_name AS name, default_character_set_name AS charset, default_collation_name AS collation FROM information_schema.schemata ORDER BY schema_name",
                Create(c => "CREATE DATABASE " + c.Q(c.Value("name")) + " CHARACTER SET " + c.Value("charset"),
                    Name(), Choice("charset", "utf8mb4", "utf8mb3", "latin1", "ascii")),
                Drop(c => "DROP DATABASE " + c.Q(c.Item.Name))) with
            {
                DefinitionSql = c => ("SHOW CREATE DATABASE " + c.Q(c.Item.Name), 1),
            },

            Administer(
                CatalogFolderKind.ServerJobs,
                """
                SELECT CONCAT(event_schema, '.', event_name) AS name, event_schema AS schema_name, event_name AS event,
                       CASE status WHEN 'ENABLED' THEN 1 ELSE 0 END AS enabled, status, definer AS owner,
                       interval_value, interval_field, execute_at, last_executed
                FROM information_schema.events ORDER BY 1
                """,
                On(CatalogActionKind.Enable, c => "ALTER EVENT " + Event(c) + " ENABLE"),
                On(CatalogActionKind.Disable, c => "ALTER EVENT " + Event(c) + " DISABLE"),
                Drop(c => "DROP EVENT " + Event(c))) with
            {
                DefinitionSql = c => ("SHOW CREATE EVENT " + Event(c), 3),
            },

            Database(CatalogFolderKind.Tablespaces, tablespaces),

            Info(CatalogFolderKind.Engines, "SELECT engine AS name, support, transactions, comment FROM information_schema.engines ORDER BY engine"),
            Info(CatalogFolderKind.CharacterSets,
                "SELECT character_set_name AS name, default_collate_name AS collation, maxlen, description FROM information_schema.character_sets ORDER BY 1"),
            Info(CatalogFolderKind.Collations,
                "SELECT collation_name AS name, character_set_name AS charset, is_default FROM information_schema.collations WHERE collation_name IS NOT NULL ORDER BY 1"),
            Info(CatalogFolderKind.Plugins,
                "SELECT CONCAT(plugin_type, '/', plugin_name) AS item_key, plugin_name AS name, plugin_version AS version, plugin_status AS status, plugin_type AS type, plugin_description AS description FROM information_schema.plugins ORDER BY 1"),
            Info(CatalogFolderKind.Settings,
                $"SELECT variable_name AS name, variable_value AS value FROM {variables}.global_variables ORDER BY variable_name"),
            Info(CatalogFolderKind.Status,
                $"SELECT variable_name AS name, variable_value AS value FROM {variables}.global_status ORDER BY variable_name"),
        ]);
    }

    private static string Event(CatalogScriptContext c) => c.Q(c.Item.Property("schema_name")) + "." + c.Q(c.Item.Property("event"));
}
