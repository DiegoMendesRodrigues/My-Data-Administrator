using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Official DynamoDB connector over <c>AWSSDK.DynamoDBv2</c> (ADR-MDA-037). Read-only: tables, key and sampled attributes, secondary
/// indexes, and one PartiQL <c>SELECT</c> at a time.
/// </summary>
public sealed class DynamoDbConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "dynamodb";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "Statements are read-only (ADR-MDA-037); writes go through the screens of one item or table (ADR-MDA-096, 102).";

    private static readonly DynamoDbDocumentEditor Editor = new();

    private static readonly DynamoDbContainerAdmin Admin = new();

    private readonly DynamoDbQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("DynamoDB", DynamoDbErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public DynamoDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Amazon DynamoDB", "Distributed", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)])
        {
            Network = new NetworkSupport(NetworkModes.Socks5, VerifyFullThroughTunnel: true),
        };
        ConnectionFactory = new DynamoDbConnectionFactory(timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new DynamoDbMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public ICatalogProvider? Catalog { get; } = DynamoDbCatalog.Build();

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new DynamoDbBrowseProvider();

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
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only PartiQL SELECT statements; the connector refuses anything else before it reaches the SDK. A SELECT without the key reads (and bills) the whole table."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Complete),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Tables, key attributes, attributes inferred from a sample of 100 items, and secondary indexes."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Tables have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by skipping rows (a filter or a page past the first reads the skipped items too); no sort; nested values appear as JSON."),
                new(CapabilityKeys.DocumentEdit, CapabilityState.Partial, "One item at a time as DynamoDB JSON, confirmed, always with a condition expression."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial, "Tables (on demand by default), TTL and deletion protection; creating a table can cost money."),
                new(CapabilityKeys.IndexAdmin, CapabilityState.Partial, "Global secondary indexes, projecting all attributes."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c =>
                    c.Key is not (CapabilityKeys.DocumentEdit or CapabilityKeys.ContainerAdmin or CapabilityKeys.IndexAdmin)),
            ]);
    }
}

/// <summary>Registration of the DynamoDB connector.</summary>
public static class DynamoDbServiceCollectionExtensions
{
    /// <summary>Registers <see cref="DynamoDbConnector"/> (stateless singleton).</summary>
    public static IServiceCollection AddMdaDynamoDbConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IDatabaseConnector, DynamoDbConnector>();
    }
}
