using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Official Redis connector over StackExchange.Redis (ADR-MDA-024). Read-only: databases with keys, the keys of a database
/// (SCAN, never KEYS), the value of one key and sections of INFO, written as a JSON command.
/// </summary>
public class RedisConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "redis";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "The Redis connector is read-only (ADR-MDA-024).";

    private readonly RedisQueryExecutor _executor = new();
    private readonly RedisUnsupportedProviders _unsupported = new();

    /// <summary>Creates the connector.</summary>
    public RedisConnector(TimeProvider timeProvider)
        : this(Id, "Redis", timeProvider)
    {
    }

    /// <summary>Creates the connector for a server that speaks the Redis protocol under another product name (Valkey, ADR-MDA-029).</summary>
    private protected RedisConnector(string id, string displayName, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(id, displayName, "KeyValue", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)]);
        ConnectionFactory = new RedisConnectionFactory(id, timeProvider);
    }

    /// <inheritdoc />
    public ConnectorDescriptor Descriptor { get; }

    /// <inheritdoc />
    public IConnectionFactory ConnectionFactory { get; }

    /// <inheritdoc />
    public IMetadataProvider MetadataProvider { get; } = new RedisMetadataProvider();

    /// <inheritdoc />
    public IQueryExecutor QueryExecutor => _executor;

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RedisBrowseProvider();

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
    public ITypeMapper TypeMapper { get; } = new RedisTypeMapper();

    /// <inheritdoc />
    public CapabilityManifest GetManifest(ConnectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new CapabilityManifest(
            Descriptor.Id,
            Version,
            ServerVersion: null,
            [
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only scan, read and info, written as a JSON command; no SQL."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Partial, "The call stops waiting at once; the server finishes the command."),
                new(CapabilityKeys.Transactions, CapabilityState.Unsupported, ReadOnlyNote),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Databases with keys and one table of keys per database; values are read with the read command."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Keys have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Keys in order over the first 100,000 matches; filter by key and type only; no sort."),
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

/// <summary>Registration of the Redis connector.</summary>
public static class RedisServiceCollectionExtensions
{
    /// <summary>Registers <see cref="RedisConnector"/> and <see cref="ValkeyConnector"/> (stateless singletons).</summary>
    public static IServiceCollection AddMdaRedisConnector(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDatabaseConnector, RedisConnector>();
        return services.AddSingleton<IDatabaseConnector, ValkeyConnector>();
    }
}
