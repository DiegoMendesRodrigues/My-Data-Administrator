using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Connectors.Isolation;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Odbc;

/// <summary>
/// Generic ODBC connector (ADR-MDA-090): a database with an ODBC driver the user installed. The driver runs in the helper
/// process. It does less than a connector of its own and does not make any database supported (EFT §2.2).
/// </summary>
public sealed class OdbcConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "odbc";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private readonly UnsupportedWriteProviders _unsupported = new(
        "ODBC", what => Error.Unsupported("odbc.unsupported", $"ODBC connections do not support {what}."));

    /// <summary>Creates the connector.</summary>
    public OdbcConnector(TimeProvider timeProvider)
        : this(timeProvider, null)
    {
    }

    internal OdbcConnector(TimeProvider timeProvider, HostLaunchOptions? launchOverride)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(
            Id, "ODBC", "Relational", Version, ["windows", "linux"],
            [nameof(AuthenticationKind.UsernamePassword), nameof(AuthenticationKind.None)],
            [OdbcConnectionString.AttributesOption, OdbcConnectionString.DialectOption],
            HasSchemas: true)
        {
            NamedParameters = false,
        };
        var provider = new OdbcProvider();
        ConnectionFactory = new OdbcConnectionFactory(provider, timeProvider, launchOverride);
        MetadataProvider = new OdbcMetadataProvider(provider);
        QueryExecutor = new AdoNetQueryExecutor(provider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } = [SchemaFolder.Tables, SchemaFolder.Views];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.Odbc);

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IAdminActionProvider AdminActions => _unsupported;

    /// <inheritdoc />
    public ISchemaReader SchemaReader => _unsupported;

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.Odbc);

    /// <inheritdoc />
    public ICapabilityProvider CapabilityProvider => this;

    /// <inheritdoc />
    public IReadOnlyList<string>? ListSources() => OdbcSources.List();

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        const string Generic = "A generic ODBC connection does not know the dialect or the catalog of the server well enough (ADR-MDA-090).";
        CapabilityDescriptor No(string key) => new(key, CapabilityState.Unsupported, Generic);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, context.ReadOnly ? CapabilityState.ReadOnly : CapabilityState.Complete,
                    context.ReadOnly ? "Read-only depends only on the statement classifier: ODBC has no read-only mode." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Partial, "Depends on the driver; otherwise the helper is ended after a grace period."),
                new(CapabilityKeys.Transactions, CapabilityState.Partial, "Depends on the driver and the database."),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Only what the driver reports: schemas, tables, views and columns."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Pages are read and skipped on this computer; no keys, search or calculation on the server."),
                No(CapabilityKeys.SchemaRead),
                No(CapabilityKeys.DataTransfer),
                No(CapabilityKeys.SchemaSync),
                No(CapabilityKeys.SchemaTransactionalDdl),
                No(CapabilityKeys.DataEdit),
                No(CapabilityKeys.DocumentEdit),
                No(CapabilityKeys.ContainerAdmin),
                No(CapabilityKeys.IndexAdmin),
                No(CapabilityKeys.KeyEdit),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                No(CapabilityKeys.DataImport),
                No(CapabilityKeys.AdminTableCreate),
                No(CapabilityKeys.AdminTableRename),
                No(CapabilityKeys.AdminTableTruncate),
                No(CapabilityKeys.AdminTableDrop),
                No(CapabilityKeys.AdminSchemaCreate),
                No(CapabilityKeys.AdminSchemaDrop),
                No(CapabilityKeys.AdminObjectDrop),
                No(CapabilityKeys.AdminSequenceWrite),
                No(CapabilityKeys.AdminIndexCreate),
                No(CapabilityKeys.AdminIndexDrop),
                No(CapabilityKeys.AccessRead),
                No(CapabilityKeys.AccessPrincipalsWrite),
                No(CapabilityKeys.AccessPrivilegesWrite),
                No(CapabilityKeys.MetadataCreateScript),
            ]);
    }
}

/// <summary>Registration of the ODBC connector.</summary>
public static class OdbcServiceCollectionExtensions
{
    /// <summary>Registers <see cref="OdbcConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaOdbcConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, OdbcConnector>();
    }
}
