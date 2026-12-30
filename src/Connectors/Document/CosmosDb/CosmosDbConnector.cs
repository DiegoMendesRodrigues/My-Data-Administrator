using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>
/// Official Cosmos DB connector for the NoSQL API over <c>Microsoft.Azure.Cosmos</c> in Gateway mode (ADR-MDA-038). Read-only:
/// databases, containers, inferred fields and one SQL <c>SELECT</c> at a time.
/// </summary>
public sealed class CosmosDbConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "cosmosdb";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "Statements are read-only (ADR-MDA-038); writes go through the screens of one item, database or container (ADR-MDA-096, 103).";

    private static readonly CosmosDbDocumentEditor Editor = new();

    private static readonly CosmosDbContainerAdmin Admin = new();

    private readonly CosmosDbQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("Cosmos DB", CosmosDbErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public CosmosDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Azure Cosmos DB (NoSQL API)", "Document", Version, ["windows", "linux"], [nameof(AuthenticationKind.UsernamePassword)])
        {
            Network = new NetworkSupport(NetworkModes.Socks5, VerifyFullThroughTunnel: true),
        };
        ConnectionFactory = new CosmosDbConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new CosmosDbMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; } = CosmosDbCatalog.Build();

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new CosmosDbBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IDocumentEditProvider DocumentEditor => Editor;

    /// <inheritdoc />
    public IContainerAdminProvider ContainerAdmin => Admin;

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
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only SELECT statements of the NoSQL API, which cannot write; anything else is refused before it leaves the process. The container is the identifier after FROM."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Databases, containers (with the partition key), fields inferred from a sample of 100 items, and the included and composite index paths."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Containers have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by OFFSET/LIMIT; sorting needs an index on the property; nested values appear as JSON; system properties are hidden."),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Partial, "One item at a time, confirmed, refused when its ETag changed; not for hierarchical partition keys. Entra ID and a real account were not tested."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial, "Databases, containers (400 RU/s manual or serverless) and throughput; throughput was not tested against a real account."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Partial, "The indexing policy of a container; not tested against a real account."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c =>
                    c.Key is not (CapabilityKeys.DocumentEdit or CapabilityKeys.ContainerAdmin or CapabilityKeys.IndexAdmin)),
            ]);
    }
}

/// <summary>Registration of the Cosmos DB connector.</summary>
public static class CosmosDbServiceCollectionExtensions
{
    /// <summary>Registers <see cref="CosmosDbConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaCosmosDbConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, CosmosDbConnector>();
    }
}
