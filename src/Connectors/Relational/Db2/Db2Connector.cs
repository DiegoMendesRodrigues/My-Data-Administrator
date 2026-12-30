using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Db2;

/// <summary>
/// Official Db2 (LUW) connector (ADR-MDA-040). The IBM driver and its native client library run in the helper process
/// (ADR-MDA-004, ADR-MDA-039); the client is installed by the user and is never redistributed (ADR-MDA-002).
/// </summary>
public sealed class Db2Connector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "db2";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public Db2Connector(TimeProvider timeProvider)
        : this(timeProvider, null)
    {
    }

    internal Db2Connector(TimeProvider timeProvider, MyDataAdministrator.Connectors.Isolation.HostLaunchOptions? launchOverride)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(
            Id, "IBM Db2", "Relational", Version, ["windows", "linux"], [nameof(AuthenticationKind.UsernamePassword)], [Db2ConnectionFactory.ClientPathOption],
            Tls: new TlsSupport([TlsModes.Disable, TlsModes.VerifyFull], ClientCertificate: false),
            HasSchemas: true)
        {
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: false),
        };
        var provider = new Db2Provider(Id, "Db2");
        ConnectionFactory = new Db2ConnectionFactory(
            provider, timeProvider, "db2", "SELECT CURRENT USER, CURRENT SERVER FROM SYSIBM.SYSDUMMY1", launchOverride);
        MetadataProvider = new Db2MetadataProvider(provider);
        SchemaReader = new Db2SchemaReader(provider);
        QueryExecutor = new Db2QueryExecutor(provider);
        Catalog = Db2Catalog.Build(QueryExecutor);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.MaterializedViews,
            SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes, SchemaFolder.Packages, SchemaFolder.Synonyms,
            SchemaFolder.Triggers,
        ];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.Db2);

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.Db2);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.Db2, AdminFlavor.Db2);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.Db2);

    /// <inheritdoc />
    public ICapabilityProvider CapabilityProvider => this;

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        const string Unvalidated = "Not validated against a real Db2 server yet.";
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, context.ReadOnly ? CapabilityState.ReadOnly : CapabilityState.Complete,
                    context.ReadOnly ? "Db2 has no read-only session: each command runs in a transaction that is rolled back." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Partial, "Cancelling depends on the driver obeying the interrupt; otherwise the helper is ended after a grace period."),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
                new(CapabilityKeys.SchemaSync, CapabilityState.Unsupported, "The DDL for Db2 was not validated against a real server, so no schema script is generated."),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete),
                new(CapabilityKeys.DataEdit, CapabilityState.Complete),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                new(CapabilityKeys.DataImport, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Partial, Unvalidated),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Partial, Unvalidated),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Partial, "TRUNCATE ... IMMEDIATE cannot run in a transaction that already changed the table."),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Partial, "Not verified against a real Db2 server."),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Partial, "Not verified against a real Db2 server."),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Partial, "Not verified against a real Db2 server."),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Partial, "Not verified against a real Db2 server."),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Unsupported, "Users and roles are not managed for this database (ADR-MDA-069)."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial,
                    "Tables are rebuilt from columns and the primary key; views, routines and triggers come as the stored text."),
            ]);
    }
}

/// <summary>Registration of the Db2 connector.</summary>
public static class Db2ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="Db2Connector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaDb2Connector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, Db2Connector>();
    }
}
