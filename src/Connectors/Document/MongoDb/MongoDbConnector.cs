using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>
/// Official MongoDB connector over the MongoDB .NET driver (ADR-MDA-023): databases, collections, fields inferred from a
/// sample, indexes, <c>find</c> and <c>countDocuments</c> as a JSON command, paged reading of a collection, editing of
/// one document at a time (ADR-MDA-080) and administration of databases, collections and indexes (ADR-MDA-096, 097). The command editor stays read-only.
/// </summary>
public class MongoDbConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Backup by <c>mongodump</c> (ADR-MDA-059); FerretDB is left out, it was not verified with the program.</summary>
    public IToolBackupProvider? ToolBackup => Descriptor.Id == "ferretdb" ? null : new MongoDbToolBackup();

    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "mongodb";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "Commands are read-only (ADR-MDA-023); writes go through the screens of one document or one collection (ADR-MDA-080, 096).";

    private static readonly MongoDbAccessEditor Access = new(roles: true);

    private static readonly MongoDbAccessEditor FerretAccess = new(roles: false);

    private static readonly MongoDbDocumentEditor Editor = new();

    private static readonly MongoDbContainerAdmin Admin = new(new HashSet<ContainerActionKind>(
        Enum.GetValues<ContainerActionKind>().Where(k => k != ContainerActionKind.EmptyContainer)));

    // FerretDB has no views or validators (ADR-MDA-097).
    private static readonly MongoDbContainerAdmin FerretAdmin = new(new HashSet<ContainerActionKind>
    {
        ContainerActionKind.CreateDatabase, ContainerActionKind.DropDatabase, ContainerActionKind.CreateContainer,
        ContainerActionKind.DropContainer, ContainerActionKind.RenameContainer, ContainerActionKind.CreateIndex,
        ContainerActionKind.DropIndex,
    });

    private readonly MongoDbQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("MongoDB", MongoDbErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public MongoDbConnector(TimeProvider timeProvider)
        : this(Id, "MongoDB", timeProvider)
    {
    }

    /// <summary>Creates the connector for a server that speaks the MongoDB protocol under another product name (FerretDB, ADR-MDA-029).</summary>
    private protected MongoDbConnector(string id, string displayName, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(id, displayName, "Document", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)], Tls: TlsSupport.OnOff)
        {
            Network = new NetworkSupport(NetworkModes.Socks5, VerifyFullThroughTunnel: true),
        };
        ConnectionFactory = new MongoDbConnectionFactory(id, timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new MongoDbMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; } = MongoDbCatalog.Build();

    /// <inheritdoc />
    public IObjectSearchProvider? ObjectSearch => new MongoDbObjectSearchProvider(MetadataProvider);

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new MongoDbBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IDocumentEditProvider DocumentEditor => Editor;

    /// <inheritdoc />
    public IContainerAdminProvider ContainerAdmin => Descriptor.Id == Id ? Admin : FerretAdmin;

    /// <inheritdoc />
    public IAccessControlProvider AccessControl => Descriptor.Id == Id ? Access : FerretAccess;

    /// <inheritdoc />
    public IAdminActionProvider AdminActions => _unsupported;

    /// <inheritdoc />
    public ISchemaReader SchemaReader => _unsupported;

    /// <inheritdoc />
    public IStreamingQueryExecutor StreamingExecutor => _executor;

    /// <inheritdoc />
    public ISqlLiteralFormatter LiteralFormatter => _unsupported;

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
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only find and countDocuments, written as a JSON command; no SQL."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Fields are inferred from a sample of 100 documents."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Collections have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by offset, sorted by _id unless a sort is chosen; nested values appear as JSON."),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Partial,
                    "One document at a time, confirmed; nested values are edited inside their top-level field; views and time series are read-only."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial,
                    Descriptor.Id == Id
                        ? "Databases, collections, views and validators; no time series or capped options."
                        : "Databases and collections; FerretDB has no views or validators (ADR-MDA-097)."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Partial, "Indexes are created and removed; to change one, remove it and create it again."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c =>
                    c.Key is not (CapabilityKeys.DocumentEdit or CapabilityKeys.ContainerAdmin or CapabilityKeys.IndexAdmin)),
            ]);
    }
}

/// <summary>Registration of the MongoDB connector.</summary>
public static class MongoDbServiceCollectionExtensions
{
    /// <summary>Registers <see cref="MongoDbConnector"/> and <see cref="FerretDbConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaMongoDbConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, MongoDbConnector>();
        return services.AddSingleton<IDatabaseConnector, FerretDbConnector>();
    }
}
