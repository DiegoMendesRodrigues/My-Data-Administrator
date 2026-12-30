using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Connectors.Relational;
using static MyDataAdministrator.Connectors.Relational.CatalogDefinitions;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>The catalog folders of Db2 (ADR-MDA-071), read only and never run against a real server.</summary>
internal static class Db2Catalog
{
    public static RelationalCatalogProvider Build(IQueryExecutor executor) => new(executor, BrowseDialect.Db2,
    [
        // Db2 creates databases with a command of its own, not SQL: the text is only copied (ADR-MDA-092).
        Database(
            CatalogFolderKind.Databases,
            "SELECT CURRENT SERVER AS \"name\" FROM SYSIBM.SYSDUMMY1",
            CopyOnly(Create(
                c => "db2 create database " + c.Value("name")!.ToUpperInvariant() + " using codeset UTF-8 territory US",
                new CatalogParameter("name", CatalogParameterType.Identifier) { Pattern = "[A-Za-z@#$][A-Za-z0-9@#$]{0,7}" }))),
        Database(CatalogFolderKind.Tablespaces,
            "SELECT TBSPACE AS \"name\", OWNER, TBSPACETYPE, DATATYPE, PAGESIZE FROM SYSCAT.TABLESPACES ORDER BY 1"),
        Database(CatalogFolderKind.BufferPools, "SELECT BPNAME AS \"name\", NPAGES, PAGESIZE FROM SYSCAT.BUFFERPOOLS ORDER BY 1"),
        Database(CatalogFolderKind.Roles, "SELECT ROLENAME AS \"name\", CREATE_TIME FROM SYSCAT.ROLES ORDER BY 1"),
        Database(CatalogFolderKind.EventMonitors, "SELECT EVMONNAME AS \"name\", OWNER FROM SYSCAT.EVENTMONITORS ORDER BY 1"),
        Info(CatalogFolderKind.Settings, "SELECT NAME AS \"name\", VALUE AS \"VALUE\" FROM SYSIBMADM.DBCFG ORDER BY 1"),
    ]);
}
