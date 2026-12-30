using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Connectors.Relational.Plans;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.PostgreSql;

/// <summary>Official PostgreSQL connector over Npgsql (ADR-MDA-010).</summary>
public class PostgreSqlConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "postgresql";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public PostgreSqlConnector(TimeProvider timeProvider)
        : this(Id, "PostgreSQL", timeProvider)
    {
    }

    /// <summary>Creates a connector for a managed service that speaks the PostgreSQL protocol (ADR-MDA-030).</summary>
    private protected PostgreSqlConnector(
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
            Tls: new TlsSupport([TlsModes.Disable, TlsModes.Allow, TlsModes.Prefer, TlsModes.Require, TlsModes.VerifyCa, TlsModes.VerifyFull]),
            HasSchemas: true)
        {
            DefaultDatabase = "postgres",
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: true),
        };
        var provider = new PostgreSqlProvider(id, displayName);
        ConnectionFactory = new PostgreSqlConnectionFactory(provider, timeProvider);
        MetadataProvider = new PostgreSqlMetadataProvider(provider);
        SchemaReader = new PostgreSqlSchemaReader(provider);
        QueryExecutor = new AdoNetQueryExecutor(provider);
        Catalog = PostgreSqlCatalog.Build(QueryExecutor);
        Debugger = id == Id ? new PostgreSqlDebugProvider() : null;
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public virtual IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.MaterializedViews,
            SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes, SchemaFolder.Aggregates,
            SchemaFolder.Triggers,
        ];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public virtual ICatalogProvider? Catalog { get; protected set; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.PostgreSql);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.PostgreSql);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.PostgreSql);

    /// <inheritdoc />
    public virtual IMonitoringProvider? Monitoring { get; } = new RelationalMonitoringProvider(MonitorFlavor.PostgreSql);

    /// <summary>Reprojection with PostGIS (ADR-MDA-079); without the extension the use case says so.</summary>
    public virtual ISpatialReprojector? SpatialReprojector { get; } = new PostGisReprojector();

    /// <inheritdoc />
    public virtual IAccessControlProvider? AccessControl { get; } = new PostgreSqlAccessControl();

    /// <inheritdoc />
    public virtual IPlanProvider? Plans { get; } = new RelationalPlanProvider(PlanFlavor.PostgreSql);

    /// <summary>Debugging of PL/pgSQL (ADR-MDA-091); not offered by managed services that were not tried.</summary>
    public IRoutineDebugProvider? Debugger { get; }

    /// <summary>Backup by <c>pg_dump</c> and restore by <c>pg_restore</c> (ADR-MDA-059).</summary>
    public virtual IToolBackupProvider? ToolBackup { get; } = new PostgreSqlToolBackup();

    /// <inheritdoc />
    public string? SnapshotIsolationLevel => "REPEATABLE READ";

    /// <inheritdoc />
    public virtual IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.PostgreSql, AdminFlavor.PostgreSql);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.PostgreSql);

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
                    context.ReadOnly ? "Sessions run with default_transaction_read_only=on." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Complete),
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
                    "Table scripts are rebuilt from the catalog: columns, defaults, constraints and indexes."),
            ]));
    }

    /// <summary>Lets a managed service replace the capabilities where it differs from PostgreSQL.</summary>
    private protected virtual CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) => capabilities;
}

/// <summary>Registration of the PostgreSQL connector.</summary>
public static class PostgreSqlServiceCollectionExtensions
{
    /// <summary>Registers <see cref="PostgreSqlConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaPostgreSqlConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, PostgreSqlConnector>();
    }
}
