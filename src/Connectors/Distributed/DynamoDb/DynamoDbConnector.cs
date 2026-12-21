using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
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

    private const string ReadOnlyNote = "The DynamoDB connector is read-only (ADR-MDA-037).";

    private readonly DynamoDbQueryExecutor _executor = new();
    private readonly DynamoDbUnsupportedProviders _unsupported = new();

    /// <summary>Creates the connector.</summary>
    public DynamoDbConnector(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(Id, "Amazon DynamoDB", "Distributed", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)]);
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
    public IDataBrowseProvider DataBrowser { get; } = new DynamoDbBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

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
    public ITypeMapper TypeMapper { get; } = new DynamoDbTypeMapper();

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
                new(CapabilityKeys.Transactions, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Tables, key attributes, attributes inferred from a sample of 100 items, and secondary indexes."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Tables have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Paged by skipping rows (a filter or a page past the first reads the skipped items too); no sort; nested values appear as JSON."),
                new(CapabilityKeys.SchemaRead, CapabilityState.Unsupported, "The connector has no relational structure to read."),
                new(CapabilityKeys.DataTransfer, CapabilityState.Unsupported, "The connector is read-only and has no tables to write."),
                new(CapabilityKeys.SchemaSync, CapabilityState.Unsupported, "The connector has no relational structure to change."),
                new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Unsupported, "The connector has no DDL."),
                new(CapabilityKeys.DataEdit, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.DataExport, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.DataImport, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableCreate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableRename, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableTruncate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminTableDrop, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminIndexCreate, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.AdminIndexDrop, CapabilityState.Unsupported, ReadOnlyNote),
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
