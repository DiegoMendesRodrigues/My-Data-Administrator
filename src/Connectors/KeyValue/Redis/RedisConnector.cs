using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Common;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Official Redis connector over StackExchange.Redis (ADR-MDA-024): databases with keys, the keys of a database (SCAN, never
/// KEYS), the value of one key and sections of INFO, written as a JSON command, which stays read-only; one key at a time is
/// changed through the key editor (ADR-MDA-081).
/// </summary>
public class RedisConnector : IDatabaseConnector, ICapabilityProvider
{
    /// <summary>Snapshot by the command line client (ADR-MDA-059).</summary>
    public IToolBackupProvider? ToolBackup => new RedisToolBackup(Descriptor.Id == "valkey");

    /// <summary>Connector ID stored in connection profiles.</summary>
    public const string Id = "redis";

    /// <summary>Connector version reported in capability manifests.</summary>
    public const string Version = "1.0.0";

    private const string ReadOnlyNote = "Commands are read-only (ADR-MDA-024); only one key at a time is changed (ADR-MDA-081).";

    private static readonly RedisAccessEditor Access = new();

    private static readonly RedisKeyEditor Editor = new();

    private static readonly RedisContainerAdmin Admin = new();

    private readonly RedisQueryExecutor _executor = new();
    private readonly UnsupportedWriteProviders _unsupported = new("Redis", RedisErrors.Unsupported);

    /// <summary>Creates the connector.</summary>
    public RedisConnector(TimeProvider timeProvider)
        : this(Id, "Redis", timeProvider)
    {
    }

    /// <summary>Creates the connector for a server that speaks the Redis protocol under another product name (Valkey, ADR-MDA-029).</summary>
    private protected RedisConnector(string id, string displayName, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Descriptor = new ConnectorDescriptor(id, displayName, "KeyValue", Version, ["windows", "linux"], [nameof(AuthenticationKind.None), nameof(AuthenticationKind.UsernamePassword)], Tls: TlsSupport.OnOff)
        {
            Network = new NetworkSupport(NetworkModes.SshForward, VerifyFullThroughTunnel: true),
        };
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
    public ICatalogProvider? Catalog { get; } = RedisCatalog.Build();

    /// <inheritdoc />
    public IDataBrowseProvider DataBrowser { get; } = new RedisBrowseProvider();

    /// <inheritdoc />
    public IDataEditProvider DataEditor => _unsupported;

    /// <inheritdoc />
    public IKeyValueEditProvider KeyValueEditor => Editor;

    /// <inheritdoc />
    public IContainerAdminProvider ContainerAdmin => Admin;

    /// <inheritdoc />
    public IAccessControlProvider AccessControl => Access;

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
                new(CapabilityKeys.QueryExecute, CapabilityState.ReadOnly, "Only scan, read and info, written as a JSON command; no SQL."),
                new(CapabilityKeys.QueryCancel, CapabilityState.Partial, "The call stops waiting at once; the server finishes the command."),
                new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial, "Databases with keys and one table of keys per database; values are read with the read command."),
                new(CapabilityKeys.MetadataCreateScript, CapabilityState.Unsupported, "Keys have no create script."),
                new(CapabilityKeys.DataBrowse, CapabilityState.Partial, "Keys in order over the first 100,000 matches; filter by key and type only; no sort."),
                new(CapabilityKeys.KeyEdit, CapabilityState.Partial,
                    "One key at a time, confirmed; text, hash, list, set, sorted set and stream entries and groups; binary values as hexadecimal; modules are not edited."),
                new(CapabilityKeys.ContainerAdmin, CapabilityState.Partial, "Only emptying a logical database (FLUSHDB), on a single server."),
                .. ReadOnlyCapabilities.Unsupported(ReadOnlyNote).Where(c => c.Key is not (CapabilityKeys.KeyEdit or CapabilityKeys.ContainerAdmin)),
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
