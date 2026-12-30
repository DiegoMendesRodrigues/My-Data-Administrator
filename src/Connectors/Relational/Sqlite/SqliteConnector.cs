using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Plans;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Reference connector of Phase 1, over Microsoft.Data.Sqlite (ADR-MDA-009). The profile endpoint
/// is the database file path.
/// </summary>
public sealed class SqliteConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "sqlite";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public SqliteConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ConnectionFactory = new SqliteConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; } = new(
        Id,
        "SQLite",
        "Relational",
        Version,
        ["windows", "linux"],
        [nameof(AuthenticationKind.None)]);

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Triggers];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new SqliteMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; } = new SqliteQueryExecutor();

    /// <inheritdoc />
    public ILocalDatabaseCreator? FileCreator { get; } = new SqliteFileCreator();

    /// <inheritdoc />
    public ICatalogProvider? Catalog => _catalog ??= SqliteCatalog.Build(QueryExecutor);

    private ICatalogProvider? _catalog;

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.Sqlite);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.Sqlite);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.Sqlite);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.Sqlite, AdminFlavor.Sqlite);

    /// <inheritdoc />
    public IPlanProvider? Plans { get; } = new RelationalPlanProvider(PlanFlavor.Sqlite);

    /// <inheritdoc />
    public IBackupProvider? Backup { get; } = new RelationalBackupProvider(BackupFlavor.Sqlite);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; } = new SqliteSchemaReader();

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.Sqlite);

    /// <inheritdoc />
    public ICapabilityProvider CapabilityProvider => this;

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, context.ReadOnly ? CapabilityState.ReadOnly : CapabilityState.Complete,
                    context.ReadOnly ? "The database file is opened read-only." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Partial, "SQLite cannot alter or drop a column's type, nullability or default, nor add or drop a constraint on an existing table; those steps appear as incompatibilities and block the script."),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete),
                new(CapabilityKeys.DataEdit, CapabilityState.Complete),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                new(CapabilityKeys.DataImport, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Partial, "SQLite has no TRUNCATE: the rows are removed with DELETE, so triggers fire and AUTOINCREMENT counters do not restart."),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Unsupported, "SQLite has no sequences."),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Complete),
            ]);
    }
}
