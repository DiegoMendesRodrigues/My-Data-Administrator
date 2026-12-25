using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>The catalog folders of Firebird (ADR-MDA-071), from the <c>RDB$</c> and <c>MON$</c> tables.</summary>
internal static class FirebirdCatalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.Firebird,
    [
        Database(
            CatalogFolderKind.EventTriggers,
            """
            SELECT TRIM(rdb$trigger_name) AS "name", rdb$trigger_type AS "type",
                   CASE WHEN COALESCE(rdb$trigger_inactive, 0) = 0 THEN 1 ELSE 0 END AS "enabled",
                   CAST(rdb$trigger_source AS VARCHAR(8000)) AS "definition"
            FROM rdb$triggers
            WHERE rdb$trigger_type BETWEEN 8192 AND 16383 AND COALESCE(rdb$system_flag, 0) = 0
            ORDER BY 1
            """,
            On(CatalogActionKind.Enable, c => "ALTER TRIGGER " + c.Q(c.Item.Name) + " ACTIVE"),
            On(CatalogActionKind.Disable, c => "ALTER TRIGGER " + c.Q(c.Item.Name) + " INACTIVE"),
            Drop(c => "DROP TRIGGER " + c.Q(c.Item.Name))),
        Database(CatalogFolderKind.Roles,
            """
            SELECT TRIM(rdb$role_name) AS "name", TRIM(rdb$owner_name) AS "owner" FROM rdb$roles ORDER BY 1
            """),
        Info(CatalogFolderKind.Collations,
            """
            SELECT TRIM(c.rdb$collation_name) AS "name", TRIM(s.rdb$character_set_name) AS "charset"
            FROM rdb$collations c JOIN rdb$character_sets s ON s.rdb$character_set_id = c.rdb$character_set_id ORDER BY 1
            """),
        Info(CatalogFolderKind.CharacterSets,
            """
            SELECT TRIM(rdb$character_set_name) AS "name", rdb$bytes_per_character AS "bytes_per_character" FROM rdb$character_sets ORDER BY 1
            """),
        Info(CatalogFolderKind.ServerProperties,
            """
            SELECT mon$database_name AS "name", mon$page_size AS "page_size", mon$ods_major AS "ods_major", mon$sql_dialect AS "sql_dialect",
                   mon$creation_date AS "created"
            FROM mon$database
            """),
    ]);
}
