using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>The catalog folders of SQLite (ADR-MDA-071), from the pragma table functions.</summary>
internal static class SqliteCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.Sqlite,
    [
        Database(CatalogFolderKind.AttachedDatabases, "SELECT name, file AS location FROM pragma_database_list ORDER BY seq"),
        Info(CatalogFolderKind.Collations, "SELECT name FROM pragma_collation_list ORDER BY name"),
        Info(CatalogFolderKind.Options, "SELECT compile_options AS name FROM pragma_compile_options ORDER BY 1"),
        Info(CatalogFolderKind.Functions,
            "SELECT name || '/' || narg AS item_key, name, narg AS arguments, max(type) AS type, max(builtin) AS builtin FROM pragma_function_list GROUP BY name, narg ORDER BY name"),
        Info(CatalogFolderKind.Plugins, "SELECT name FROM pragma_module_list ORDER BY name"),
        Info(CatalogFolderKind.Settings,
            """
            SELECT 'journal_mode' AS name, CAST(journal_mode AS TEXT) AS value FROM pragma_journal_mode
            UNION ALL SELECT 'page_size', CAST(page_size AS TEXT) FROM pragma_page_size
            UNION ALL SELECT 'page_count', CAST(page_count AS TEXT) FROM pragma_page_count
            UNION ALL SELECT 'foreign_keys', CAST(foreign_keys AS TEXT) FROM pragma_foreign_keys
            UNION ALL SELECT 'encoding', encoding FROM pragma_encoding
            UNION ALL SELECT 'user_version', CAST(user_version AS TEXT) FROM pragma_user_version
            UNION ALL SELECT 'auto_vacuum', CAST(auto_vacuum AS TEXT) FROM pragma_auto_vacuum
            UNION ALL SELECT 'synchronous', CAST(synchronous AS TEXT) FROM pragma_synchronous
            """),
    ]);
}
