namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// An official connector. Implementations wrap one driver and never expose driver types outside
/// the connector assembly (DADS §9.1).
/// </summary>
public interface IDatabaseConnector
{
    /// <summary>Static description.</summary>
    ConnectorDescriptor Descriptor { get; }

    /// <summary>Opens and tests connections.</summary>
    IConnectionFactory ConnectionFactory { get; }

    /// <summary>Creates database files, on the embedded engines.</summary>
    ILocalDatabaseCreator? FileCreator => null;

    /// <summary>
    /// Addresses registered on this computer that a profile of this connector may use (ODBC data sources and drivers); null when
    /// the address is typed. Only names, never credentials.
    /// </summary>
    IReadOnlyList<string>? ListSources() => null;

    /// <summary>Debugging of routines (ADR-MDA-091), null when the database has none.</summary>
    Debugging.IRoutineDebugProvider? Debugger => null;

    /// <summary>Reads metadata.</summary>
    IMetadataProvider MetadataProvider { get; }

    /// <summary>Executes commands.</summary>
    IQueryExecutor QueryExecutor { get; }

    /// <summary>Builds paged reads of tables and views.</summary>
    IDataBrowseProvider DataBrowser { get; }

    /// <summary>Builds the commands that edit rows of a table.</summary>
    IDataEditProvider DataEditor { get; }

    /// <summary>Writes one document at a time (ADR-MDA-080); <c>null</c> when the connector does not.</summary>
    IDocumentEditProvider? DocumentEditor => null;

    /// <summary>Writes one key at a time (ADR-MDA-081); <c>null</c> when the connector does not.</summary>
    IKeyValueEditProvider? KeyValueEditor => null;

    /// <summary>Administration of databases, collections and indexes; <c>null</c> when the connector has none (ADR-MDA-096).</summary>
    IContainerAdminProvider? ContainerAdmin => null;

    /// <summary>Scripts of the administrative actions (create, rename, truncate and drop table; create and drop index).</summary>
    IAdminActionProvider AdminActions { get; }

    /// <summary>Reads the structure of the database (tables, keys, indexes) for reverse engineering and comparison (ADR-MDA-025).</summary>
    ISchemaReader SchemaReader { get; }

    /// <summary>Streams the rows of a read to a sink (exports).</summary>
    IStreamingQueryExecutor StreamingExecutor { get; }

    /// <summary>Writes SQL literals in the dialect of the connector.</summary>
    ISqlLiteralFormatter LiteralFormatter { get; }

    /// <summary>Declares capabilities.</summary>
    ICapabilityProvider CapabilityProvider { get; }

    /// <summary>The kinds of object the connector reads in a schema or database, shown even when empty (ADR-MDA-070).</summary>
    IReadOnlyList<SchemaFolder> SchemaFolders => [];

    /// <summary>Sessions, locks and ending a session (RF-MDA-050); <c>null</c> when the connector has no such view.</summary>
    IMonitoringProvider? Monitoring => null;

    /// <summary>Databases, extensions, jobs, system information and other catalog folders (ADR-MDA-071); <c>null</c> when the connector has none.</summary>
    ICatalogProvider? Catalog => null;

    /// <summary>Search of objects in the whole database (ADR-MDA-074); <c>null</c> when the connector has none.</summary>
    IObjectSearchProvider? ObjectSearch => null;

    /// <summary>Reprojects shapes on the server (RF-MDA-038, ADR-MDA-079); <c>null</c> when the connector cannot.</summary>
    ISpatialReprojector? SpatialReprojector => null;

    /// <summary>Plans as a tree (RF-MDA-052); <c>null</c> when the connector only has the text plan, or none.</summary>
    IPlanProvider? Plans => null;

    /// <summary>Backup and restore with the server's own commands (RF-MDA-054); <c>null</c> when the connector has none.</summary>
    IBackupProvider? Backup => null;

    /// <summary>Backup by a client program of the database (ADR-MDA-059), or <c>null</c> when there is none.</summary>
    IToolBackupProvider? ToolBackup => null;

    /// <summary>Users, roles and privileges (ADR-MDA-069); <c>null</c> when the connector has none.</summary>
    IAccessControlProvider? AccessControl => null;

    /// <summary>
    /// Isolation level that reads several tables as they were at one moment without blocking who writes (copy of a database,
    /// ADR-MDA-064), or <c>null</c> when the database has none.
    /// </summary>
    string? SnapshotIsolationLevel => null;
}
