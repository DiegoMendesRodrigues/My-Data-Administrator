using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Oracle;

/// <summary>Official Oracle Database connector over ODP.NET (ADR-MDA-032).</summary>
public sealed class OracleConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "oracle";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public OracleConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Oracle Database", "Relational", Version, ["windows", "linux"], [nameof(AuthenticationKind.UsernamePassword)], HasSchemas: true)
        {
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: false),
        };
        var provider = new OracleProvider(Id, "Oracle");
        ConnectionFactory = new OracleConnectionFactory(provider, timeProvider);
        MetadataProvider = new OracleMetadataProvider(provider);
        SchemaReader = new OracleSchemaReader(provider);
        QueryExecutor = new OracleQueryExecutor(provider);
        Catalog = OracleCatalog.Build(QueryExecutor);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.MaterializedViews,
            SchemaFolder.Functions, SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes, SchemaFolder.Aggregates,
            SchemaFolder.Packages, SchemaFolder.Synonyms, SchemaFolder.Triggers,
        ];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.Oracle);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.Oracle);

    /// <inheritdoc />
    public IAccessControlProvider? AccessControl { get; } = new OracleAccessControl();

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.Oracle);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.Oracle, AdminFlavor.Oracle);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.Oracle);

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
            [
                new(CapabilityKeys.QueryExecute, context.ReadOnly ? CapabilityState.ReadOnly : CapabilityState.Complete,
                    context.ReadOnly
                        ? "Each command runs in a SET TRANSACTION READ ONLY transaction that is rolled back; DDL commits on its own, so the statement classifier is the guard for it."
                        : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Partial, "Oracle has no multi-row VALUES before 23ai; rows go one INSERT each."),
                new(CapabilityKeys.SchemaSync, CapabilityState.Complete),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, "Oracle commits each DDL statement on its own; a failure in the middle leaves the earlier steps applied."),
                new(CapabilityKeys.DataEdit, CapabilityState.Complete),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                new(CapabilityKeys.DataImport, CapabilityState.Partial, "Rows go one INSERT each, so large imports are slower than in the other relational connectors."),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Complete),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial,
                    "Scripts come from DBMS_METADATA and need access to the object; packages are not listed."),
            ]);
    }
}

/// <summary>Registration of the Oracle connector.</summary>
public static class OracleServiceCollectionExtensions
{
    /// <summary>Registers <see cref="OracleConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaOracleConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, OracleConnector>();
    }
}
