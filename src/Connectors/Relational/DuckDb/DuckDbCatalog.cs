using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>The catalog folders of DuckDB (ADR-MDA-071). Extensions are only listed: the connector never downloads them (ADR-MDA-013).</summary>
internal static class DuckDbCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.DuckDb,
    [
        Database(CatalogFolderKind.AttachedDatabases,
            "SELECT database_name AS name, path AS location, type, readonly FROM duckdb_databases() WHERE NOT internal ORDER BY 1"),
        Database(CatalogFolderKind.Extensions,
            "SELECT extension_name AS name, loaded, installed, description FROM duckdb_extensions() ORDER BY 1"),
        Info(CatalogFolderKind.Collations, "SELECT collname AS name FROM pragma_collations() ORDER BY 1"),
        Info(CatalogFolderKind.Settings, "SELECT name, value, description, input_type, scope FROM duckdb_settings() ORDER BY name"),
    ]);
}
