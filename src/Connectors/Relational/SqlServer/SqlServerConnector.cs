using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Connectors.Relational.Plans;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.SqlServer;

/// <summary>Official SQL Server connector over Microsoft.Data.SqlClient (ADR-MDA-011).</summary>
public class SqlServerConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "sqlserver";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public SqlServerConnector(TimeProvider timeProvider)
        : this(Id, "SQL Server", timeProvider)
    {
    }

    /// <summary>Creates a connector for a managed service that speaks the SQL Server protocol (ADR-MDA-030).</summary>
    private protected SqlServerConnector(
        string id,
        string displayName,
        TimeProvider timeProvider,
        IReadOnlyList<string>? authenticationKinds = null,
        IReadOnlyList<string>? providerOptionKeys = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(
            id, displayName, "Relational", Version, ["windows", "linux"],
            authenticationKinds ?? [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.Integrated)],
            providerOptionKeys,
            Tls: new TlsSupport([TlsModes.Require, TlsModes.VerifyFull, TlsModes.Strict], ClientCertificate: false, CaPinsServer: true),
            HasSchemas: true)
        {
            DefaultDatabase = "master",

            // Azure SQL may redirect the client to another host, which would leave the tunnel.
            Network = id.StartsWith("azure-", StringComparison.Ordinal)
                ? NetworkSupport.None
                : new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: true),
        };
        var provider = new SqlServerProvider(id, displayName);
        ConnectionFactory = new SqlServerConnectionFactory(provider, timeProvider);
        MetadataProvider = new SqlServerMetadataProvider(provider);
        QueryExecutor = new SqlServerQueryExecutor(provider);
        Catalog = SqlServerCatalog.Build(QueryExecutor);
        SchemaReader = new SqlServerSchemaReader(provider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public virtual IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions,
            SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes, SchemaFolder.Aggregates,
            SchemaFolder.Synonyms, SchemaFolder.Triggers,
        ];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public virtual ICatalogProvider? Catalog { get; protected set; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.SqlServer);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.SqlServer);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.SqlServer);

    /// <inheritdoc />
    public virtual IMonitoringProvider? Monitoring { get; } = new RelationalMonitoringProvider(MonitorFlavor.SqlServer);

    /// <inheritdoc />
    public virtual IAccessControlProvider? AccessControl { get; } = new SqlServerAccessControl();

    /// <inheritdoc />
    public IPlanProvider? Plans { get; } = new RelationalPlanProvider(PlanFlavor.SqlServer);

    /// <inheritdoc />
    public virtual IBackupProvider? Backup { get; } = new RelationalBackupProvider(BackupFlavor.SqlServer);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.SqlServer, AdminFlavor.SqlServer);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.SqlServer);

    /// <inheritdoc />
    public ICapabilityProvider CapabilityProvider => this;

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            Adjust([
                new(CapabilityKeys.QueryExecute, context.ReadOnly ? CapabilityState.ReadOnly : CapabilityState.Complete,
                    context.ReadOnly ? "Each command runs in a transaction that is rolled back if it changed data." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Partial, "SQL Server keeps a default as a named constraint, so a change of default is not scripted."),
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
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Complete),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial,
                    "Table scripts are rebuilt from the catalog: columns, keys, foreign keys, checks, defaults and indexes."),
            ]));
    }

    /// <summary>Lets a managed service replace the capabilities where it differs from SQL Server.</summary>
    private protected virtual CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) => capabilities;
}

/// <summary>Registration of the SQL Server connector.</summary>
public static class SqlServerServiceCollectionExtensions
{
    /// <summary>Registers <see cref="SqlServerConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaSqlServerConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, SqlServerConnector>();
    }
}
