using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Connectors.Relational.Plans;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MySql;

/// <summary>Connector shared by MySQL and MariaDB over MySqlConnector (ADR-MDA-012).</summary>
public abstract class MySqlFamilyConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector with its profile ID and product name.</summary>
    private protected MySqlFamilyConnector(
        string id,
        string displayName,
        TimeProvider timeProvider,
        string? dialectId = null,
        IReadOnlyList<string>? authenticationKinds = null,
        IReadOnlyList<string>? providerOptionKeys = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var provider = new MySqlFamilyProvider(id, displayName, dialectId);
        Descriptor = new ConnectorDescriptor(id, displayName, "Relational", Version, ["windows", "linux"], authenticationKinds ?? [nameof(AuthenticationKind.UsernamePassword)], providerOptionKeys,
            Tls: new TlsSupport([TlsModes.Disable, TlsModes.Prefer, TlsModes.Require, TlsModes.VerifyCa, TlsModes.VerifyFull]))
        {
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: true),
        };
        ConnectionFactory = new MySqlFamilyConnectionFactory(provider, timeProvider);
        MetadataProvider = new MySqlFamilyMetadataProvider(provider);
        SchemaReader = new MySqlFamilySchemaReader(provider);
        AdminActions = new RelationalAdminBuilder(BrowseDialect.MySql, AdminFlavor.MySql, provider.DialectId);
        Plans = new RelationalPlanProvider(provider.DialectId == "mariadb" ? PlanFlavor.MariaDb : PlanFlavor.MySql);
        Monitoring = new RelationalMonitoringProvider(provider.DialectId == "mariadb" ? MonitorFlavor.MariaDb : MonitorFlavor.MySql);
        AccessControl = new MySqlAccessControl(provider.DialectId == "mariadb");
        QueryExecutor = new AdoNetQueryExecutor(provider);
        Catalog = MySqlCatalog.Build(QueryExecutor, provider.DialectId == "mariadb");
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public virtual IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Triggers];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <summary>Backup by the client programs (ADR-MDA-059); SingleStore has its own backup command and is left out.</summary>
    public IToolBackupProvider? ToolBackup => Descriptor.Id == "singlestore" ? null : new MySqlToolBackup(Descriptor.Id == "mariadb");

    /// <summary>InnoDB reads from one snapshot; SingleStore only has READ COMMITTED.</summary>
    public string? SnapshotIsolationLevel => Descriptor.Id == "singlestore" ? null : "REPEATABLE READ";

    /// <inheritdoc />
    public virtual ICatalogProvider? Catalog { get; protected set; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.MySql);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.MySql);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.MySql);

    /// <inheritdoc />
    public virtual IMonitoringProvider? Monitoring { get; protected set; }

    /// <inheritdoc />
    public virtual IAccessControlProvider? AccessControl { get; protected set; }

    /// <inheritdoc />
    public virtual IPlanProvider? Plans { get; }

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; }

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.MySql);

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
                    context.ReadOnly ? "Sessions run SET SESSION TRANSACTION READ ONLY." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Complete),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, "MySQL and MariaDB commit each DDL statement on its own; a failure in the middle leaves the earlier steps applied."),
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
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                Descriptor.Id == "mariadb"
                    ? new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Complete)
                    : new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Unsupported, "MySQL has no sequences."),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Complete),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Complete),
            ]));
    }

    /// <summary>Lets a managed service replace the capabilities where it differs from MySQL.</summary>
    private protected virtual CapabilityDescriptor[] Adjust(CapabilityDescriptor[] capabilities) => capabilities;
}

/// <summary>Official MySQL connector.</summary>
public sealed class MySqlServerConnector(TimeProvider timeProvider) : MySqlFamilyConnector(Id, "MySQL", timeProvider)
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "mysql";
}

/// <summary>Official MariaDB connector.</summary>
public sealed class MariaDbConnector(TimeProvider timeProvider) : MySqlFamilyConnector(Id, "MariaDB", timeProvider)
{
    /// <summary>MariaDB also has sequences.</summary>
    public override IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [SchemaFolder.Tables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.Triggers];

    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "mariadb";
}

/// <summary>Registration of the MySQL and MariaDB connectors.</summary>
public static class MySqlServiceCollectionExtensions
{
    /// <summary>Registers <see cref="MySqlServerConnector"/> and <see cref="MariaDbConnector"/> (stateless singletons).</summary>
    public static IServiceCollection AddMdaMySqlConnectors(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, MySqlServerConnector>();
        return services.AddSingleton<IDatabaseConnector, MariaDbConnector>();
    }
}
