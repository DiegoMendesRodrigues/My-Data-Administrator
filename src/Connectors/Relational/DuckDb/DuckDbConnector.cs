using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Plans;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DuckDb;

/// <summary>
/// Official DuckDB connector over DuckDB.NET (ADR-MDA-013). The profile endpoint is an existing
/// database file or <c>:memory:</c>; both query CSV, Parquet and JSON files directly. With a user name it is the host of a
/// DuckDB server that speaks the PostgreSQL wire protocol (ADR-MDA-065).
/// </summary>
public sealed class DuckDbConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "duckdb";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public DuckDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var provider = new DuckDbProvider();
        ConnectionFactory = new DuckDbConnectionFactory(provider, timeProvider);
        MetadataProvider = new DuckDbMetadataProvider(provider);
        QueryExecutor = new DuckDbQueryExecutor(provider);
        Catalog = DuckDbCatalog.Build(QueryExecutor);
        SchemaReader = new DuckDbSchemaReader(provider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; } = new(Id, "DuckDB", "Relational", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)], HasSchemas: true);

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions, SchemaFolder.Sequences, SchemaFolder.DataTypes];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public ILocalDatabaseCreator? FileCreator { get; } = new DuckDbFileCreator();

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.DuckDb);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.DuckDb);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.DuckDb);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.DuckDb, AdminFlavor.DuckDb);

    /// <inheritdoc />
    public IPlanProvider? Plans { get; } = new RelationalPlanProvider(PlanFlavor.DuckDb);

    /// <inheritdoc />
    public IBackupProvider? Backup { get; } = new RelationalBackupProvider(BackupFlavor.DuckDb, session => session is DuckDbSession { IsServer: true });

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.DuckDb);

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
                    context.ReadOnly ? "A database file is opened with ACCESS_MODE=READ_ONLY; on a DuckDB server the application refuses what is not a read." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete, "Snapshot isolation only."),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Partial, "DuckDB cannot add or drop constraints on an existing table; those steps appear as incompatibilities and block the script."),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete),
                new(CapabilityKeys.DataEdit, CapabilityState.Complete),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                new(CapabilityKeys.DataImport, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Partial, "DuckDB refuses to rename a table that an index or another catalog entry depends on."),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Partial, "DuckDB creates and drops sequences but cannot alter one."),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial, "Constraints have no separate script; they are part of the table."),
            ]);
    }
}

/// <summary>Registration of the DuckDB connector.</summary>
public static class DuckDbServiceCollectionExtensions
{
    /// <summary>Registers <see cref="DuckDbConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaDuckDbConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, DuckDbConnector>();
    }
}
