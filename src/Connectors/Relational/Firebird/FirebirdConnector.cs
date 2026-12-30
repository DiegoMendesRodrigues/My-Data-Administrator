using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Connectors.Relational.Access;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Firebird;

/// <summary>Official Firebird connector over FirebirdClient, network mode only (ADR-MDA-033).</summary>
public sealed class FirebirdConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Backup and restore by <c>gbak</c> (ADR-MDA-059).</summary>
    public IToolBackupProvider? ToolBackup { get; } = new FirebirdToolBackup();

    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "firebird";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    /// <summary>Creates the connector.</summary>
    public FirebirdConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Firebird", "Relational", Version, ["windows", "linux"], [nameof(AuthenticationKind.UsernamePassword)])
        {
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: true),
        };
        var provider = new FirebirdProvider(Id, "Firebird");
        var factory = new FirebirdConnectionFactory(provider, timeProvider);
        ConnectionFactory = factory;
        MetadataProvider = new FirebirdMetadataProvider(provider);
        SchemaReader = new FirebirdSchemaReader(provider);
        QueryExecutor = new FirebirdQueryExecutor(provider);
        Catalog = FirebirdCatalog.Build(QueryExecutor, factory);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IReadOnlyList<SchemaFolder> SchemaFolders { get; } =
        [
            SchemaFolder.Tables, SchemaFolder.ForeignTables, SchemaFolder.Indexes, SchemaFolder.Views, SchemaFolder.Functions,
            SchemaFolder.Procedures, SchemaFolder.Sequences, SchemaFolder.DataTypes,
            SchemaFolder.Packages, SchemaFolder.Triggers,
        ];

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; }

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; }

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor { get; }

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch { get; } = new RelationalObjectSearchProvider(SearchFlavor.Firebird);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RelationalBrowseBuilder(BrowseDialect.Firebird);

    /// <inheritdoc />
    public IAccessControlProvider? AccessControl { get; } = new FirebirdAccessControl();

    /// <inheritdoc />
    public IDataEditProvider DataEditor { get; } = new RelationalEditBuilder(BrowseDialect.Firebird);

    /// <inheritdoc />
    public IAdminActionProvider AdminActions { get; } = new RelationalAdminBuilder(BrowseDialect.Firebird, AdminFlavor.Firebird);

    /// <inheritdoc />
    public ISchemaReader SchemaReader { get; }

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => (IStreamingQueryExecutor)QueryExecutor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter { get; } = new SqlLiteralFormatter(BrowseDialect.Firebird);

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
                    context.ReadOnly ? "Each command runs in a READ ONLY transaction that is rolled back; the server refuses any write." : null),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.Transactions, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.DataBrowse, CapabilityState.Complete),
                new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
                new(CapabilityKeys.DataTransfer, CapabilityState.Partial, "Firebird has no multi-row VALUES; rows go one INSERT each."),
                new(CapabilityKeys.SchemaSync, CapabilityState.Complete),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete),
                new(CapabilityKeys.DataEdit, CapabilityState.Complete),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Unsupported, "A relational database has no documents to edit."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Unsupported, "A relational database is administered by its own screens."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Unsupported, "A relational database has no keys to edit."),
                new(CapabilityKeys.DataExport, CapabilityState.Complete),
                new(CapabilityKeys.DataImport, CapabilityState.Partial, "Rows go one INSERT each, so large imports are slower than in the other relational connectors."),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Unsupported, "Firebird has no statement to rename a table."),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Partial, "Firebird has no TRUNCATE: the rows are removed with DELETE and triggers fire."),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSchemaCreate, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminSchemaDrop, CapabilityState.Unsupported, "A schema here is the database or the user, or does not exist."),
                new(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete),
                new(CapabilityKeys.AdminSequenceWrite, CapabilityState.Partial, "Only the start, the increment and restarting."),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Complete),
                new(CapabilityKeys.AccessRead, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrincipalsWrite, CapabilityState.Complete),
                new(CapabilityKeys.AccessPrivilegesWrite, CapabilityState.Complete),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Partial,
                    "Tables, views, sequences and indexes are rebuilt from the catalog; routines and triggers come as the stored body without their header."),
            ]);
    }
}

/// <summary>Registration of the Firebird connector.</summary>
public static class FirebirdServiceCollectionExtensions
{
    /// <summary>Registers <see cref="FirebirdConnector"/> as an official connector (stateless singleton).</summary>
    public static IServiceCollection AddMdaFirebirdConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, FirebirdConnector>();
    }
}
