using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Domain.Connections;

/// <summary>
/// A saved connection. Passwords and tokens are never stored here: <see cref="Secret"/> only
/// references the operating-system secret store (DADS §7.1).
/// </summary>
public sealed class ConnectionProfile
{
    /// <summary>Maximum length of <see cref="Name"/>.</summary>
    public const int MaxNameLength = 200;

    /// <summary>Maximum length of <see cref="Endpoint"/>.</summary>
    public const int MaxEndpointLength = 2048;

    /// <summary>Maximum length of <see cref="Group"/>.</summary>
    public const int MaxGroupLength = 100;

    /// <summary>Smallest allowed connection timeout, in seconds.</summary>
    public const int MinConnectTimeoutSeconds = 1;

    /// <summary>Largest allowed connection timeout, in seconds.</summary>
    public const int MaxConnectTimeoutSeconds = 600;

    private ConnectionProfile(
        ConnectionId id,
        string name,
        ConnectorId connectorId,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        string? databaseOrCatalog,
        string? userName,
        SecretReference? secret,
        bool readOnly,
        bool requireTls,
        int connectTimeoutSeconds,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        string? group,
        IReadOnlyDictionary<string, string> providerOptions)
    {
        ProviderOptions = providerOptions;
        Id = id;
        Group = group;
        Name = name;
        ConnectorId = connectorId;
        Environment = environment;
        Authentication = authentication;
        Endpoint = endpoint;
        DatabaseOrCatalog = databaseOrCatalog;
        UserName = userName;
        Secret = secret;
        ReadOnly = readOnly;
        RequireTls = requireTls;
        ConnectTimeoutSeconds = connectTimeoutSeconds;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>Profile identifier.</summary>
    public ConnectionId Id { get; }

    /// <summary>Display name chosen by the user.</summary>
    public string Name { get; private set; }

    /// <summary>Connector that serves this profile.</summary>
    public ConnectorId ConnectorId { get; }

    /// <summary>Environment the profile points to.</summary>
    public EnvironmentKind Environment { get; private set; }

    /// <summary>Authentication method.</summary>
    public AuthenticationKind Authentication { get; private set; }

    /// <summary>Folder the profile is listed under (RF-MDA-001); null when ungrouped.</summary>
    public string? Group { get; private set; }

    /// <summary>Server address, file path or service endpoint, as the connector expects it.</summary>
    public string Endpoint { get; private set; }

    /// <summary>Default database or catalog, if any.</summary>
    public string? DatabaseOrCatalog { get; private set; }

    /// <summary>User name, if the authentication method uses one.</summary>
    public string? UserName { get; private set; }

    /// <summary>Reference to the stored secret, if any.</summary>
    public SecretReference? Secret { get; private set; }

    /// <summary>Whether the profile only allows read operations.</summary>
    public bool ReadOnly { get; private set; }

    /// <summary>Whether the connection must use validated TLS.</summary>
    public bool RequireTls { get; private set; }

    /// <summary>Connection timeout, in seconds.</summary>
    public int ConnectTimeoutSeconds { get; private set; }

    /// <summary>Creation time (UTC).</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>Last update time (UTC).</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Connector-specific options (cloud region, tenant, provider profile name...). Never secrets: the keys are
    /// checked against <see cref="IsSensitiveOptionKey"/> and the secret goes to the secret store (ADR-MDA-028).
    /// </summary>
    public IReadOnlyDictionary<string, string> ProviderOptions { get; private set; }

    /// <summary>Most options a profile may carry.</summary>
    public const int MaxProviderOptions = 20;

    /// <summary>Longest option value.</summary>
    public const int MaxProviderOptionValueLength = 256;

    /// <summary>Whether the key looks like it would hold a secret; such keys are refused.</summary>
    public static bool IsSensitiveOptionKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        string[] words = ["password", "passwd", "pwd", "secret", "token", "credential", "apikey", "api_key", "api-key", "accesskey", "access_key", "access-key", "privatekey", "private_key", "sas"];
        return words.Any(w => key.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a secret is stored for this profile.</summary>
    public bool HasStoredSecret => Secret is not null;

    /// <summary>How the server is reached; null connects directly (ADR-MDA-088).</summary>
    public NetworkRoute? Route { get; private set; }

    /// <summary>Every secret the profile owns: password, route and proxy.</summary>
    public IEnumerable<SecretReference> AllSecrets =>
        new[] { Secret, Route?.Secret, Route?.Proxy?.Secret }.OfType<SecretReference>();

    /// <summary>
    /// Creates a new profile, validating user input. Invalid input is an expected failure and
    /// returns a validation error.
    /// </summary>
    public static Result<ConnectionProfile> Create(
        string name,
        ConnectorId connectorId,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        string? databaseOrCatalog,
        string? userName,
        SecretReference? secret,
        bool readOnly,
        bool requireTls,
        int connectTimeoutSeconds,
        DateTimeOffset nowUtc,
        string? group = null,
        IReadOnlyDictionary<string, string>? providerOptions = null,
        NetworkRoute? route = null)
    {
        var error = Validate(name, connectorId, environment, authentication, endpoint, connectTimeoutSeconds, group)
            ?? ValidateOptions(providerOptions);
        if (error is not null)
        {
            return error;
        }

        return new ConnectionProfile(
            ConnectionId.New(),
            name.Trim(),
            connectorId,
            environment,
            authentication,
            endpoint.Trim(),
            NullIfBlank(databaseOrCatalog),
            NullIfBlank(userName),
            secret,
            readOnly,
            requireTls,
            connectTimeoutSeconds,
            nowUtc.ToUniversalTime(),
            nowUtc.ToUniversalTime(),
            NullIfBlank(group),
            CopyOptions(providerOptions))
        {
            Route = route,
        };
    }

    /// <summary>
    /// Rebuilds a profile from trusted persisted state, without generating a new identifier.
    /// </summary>
    /// <exception cref="ArgumentException">The persisted state violates an invariant.</exception>
    public static ConnectionProfile Restore(
        ConnectionId id,
        string name,
        ConnectorId connectorId,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        string? databaseOrCatalog,
        string? userName,
        SecretReference? secret,
        bool readOnly,
        bool requireTls,
        int connectTimeoutSeconds,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        string? group = null,
        IReadOnlyDictionary<string, string>? providerOptions = null,
        NetworkRoute? route = null)
    {
        var error = Validate(name, connectorId, environment, authentication, endpoint, connectTimeoutSeconds, group);
        if (error is not null)
        {
            throw new ArgumentException($"Persisted connection profile is invalid: {error.Code}.");
        }

        return new ConnectionProfile(
            id, name, connectorId, environment, authentication, endpoint, databaseOrCatalog, userName,
            secret, readOnly, requireTls, connectTimeoutSeconds, createdAtUtc, updatedAtUtc, NullIfBlank(group), CopyOptions(providerOptions))
        {
            Route = route,
        };
    }

    /// <summary>
    /// Edits the profile (RF-MDA-001). The connector cannot change: it defines what the endpoint
    /// means. Invalid input returns a validation error and leaves the profile unchanged.
    /// </summary>
    public Result<Unit> Update(
        string name,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        string? databaseOrCatalog,
        string? userName,
        bool readOnly,
        bool requireTls,
        int connectTimeoutSeconds,
        string? group,
        DateTimeOffset nowUtc,
        IReadOnlyDictionary<string, string>? providerOptions = null,
        NetworkRoute? route = null)
    {
        var error = Validate(name, ConnectorId, environment, authentication, endpoint, connectTimeoutSeconds, group)
            ?? ValidateOptions(providerOptions);
        if (error is not null)
        {
            return error;
        }

        Name = name.Trim();
        Environment = environment;
        Authentication = authentication;
        Endpoint = endpoint.Trim();
        DatabaseOrCatalog = NullIfBlank(databaseOrCatalog);
        UserName = NullIfBlank(userName);
        ReadOnly = readOnly;
        RequireTls = requireTls;
        ConnectTimeoutSeconds = connectTimeoutSeconds;
        Group = NullIfBlank(group);
        ProviderOptions = CopyOptions(providerOptions);
        Route = route;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
        return Result.Success();
    }

    /// <summary>Gives the profile another name, without touching its settings.</summary>
    public Result<Unit> Rename(string name, DateTimeOffset nowUtc)
    {
        var error = Validate(name, ConnectorId, Environment, Authentication, Endpoint, ConnectTimeoutSeconds, Group);
        if (error is not null)
        {
            return error;
        }

        Name = name.Trim();
        UpdatedAtUtc = nowUtc.ToUniversalTime();
        return Result.Success();
    }

    /// <summary>Lists the profile under another group; blank takes it out of any group.</summary>
    public Result<Unit> MoveToGroup(string? group, DateTimeOffset nowUtc)
    {
        var error = Validate(Name, ConnectorId, Environment, Authentication, Endpoint, ConnectTimeoutSeconds, group);
        if (error is not null)
        {
            return error;
        }

        Group = NullIfBlank(group);
        UpdatedAtUtc = nowUtc.ToUniversalTime();
        return Result.Success();
    }

    /// <summary>
    /// Creates a copy with a new identifier and name. The copy has no secret: the caller copies
    /// the stored secret under a new reference, so deleting one profile never breaks the other.
    /// </summary>
    public Result<ConnectionProfile> Duplicate(string name, DateTimeOffset nowUtc) =>
        Create(
            name, ConnectorId, Environment, Authentication, Endpoint, DatabaseOrCatalog, UserName,
            secret: null, ReadOnly, RequireTls, ConnectTimeoutSeconds, nowUtc, Group, ProviderOptions, Route?.WithoutSecrets());

    /// <summary>Replaces the secret reference, e.g. after the user changes the password.</summary>
    public void ReplaceSecret(SecretReference? secret, DateTimeOffset nowUtc)
    {
        Secret = secret;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    /// <summary>Replaces the secret references of the route, keeping its settings.</summary>
    public void ReplaceRouteSecrets(SecretReference? routeSecret, SecretReference? proxySecret, DateTimeOffset nowUtc)
    {
        if (Route is null)
        {
            return;
        }

        Route = Route with { Secret = routeSecret, Proxy = Route.Proxy is null ? null : Route.Proxy with { Secret = proxySecret } };
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    /// <summary>
    /// The same connection pointed at another database of its server (ADR-MDA-072). The copy only opens a session and is
    /// never saved.
    /// </summary>
    public ConnectionProfile ForDatabase(string database)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        var copy = (ConnectionProfile)MemberwiseClone();
        copy.DatabaseOrCatalog = database;
        return copy;
    }

    /// <summary>Builds the immutable context used by connectors and safety checks.</summary>
    public ConnectionContext ToContext() =>
        new(Id, ConnectorId, Environment, ReadOnly, DatabaseOrCatalog)
        {
            // Only the generic connector takes a dialect from the profile: for the others it would change what the
            // classifier reads as a write (ADR-MDA-090).
            SqlDialect = ConnectorId.Value == "odbc" && ProviderOptions.TryGetValue("sql_dialect", out var dialect) && dialect.Trim().Length > 0
                ? dialect.Trim()
                : null,
        };

    private static Error? Validate(
        string name,
        ConnectorId connectorId,
        EnvironmentKind environment,
        AuthenticationKind authentication,
        string endpoint,
        int connectTimeoutSeconds,
        string? group)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Error.Validation("connection.name_required", "Connection name is required.");
        }

        if (name.Trim().Length > MaxNameLength)
        {
            return Error.Validation(
                "connection.name_too_long", $"Connection name must have at most {MaxNameLength} characters.");
        }

        if (string.IsNullOrEmpty(connectorId.Value))
        {
            return Error.Validation("connection.connector_required", "A connector is required.");
        }

        if (!Enum.IsDefined(environment))
        {
            return Error.Validation("connection.environment_invalid", "Unknown environment.");
        }

        if (!Enum.IsDefined(authentication))
        {
            return Error.Validation("connection.authentication_invalid", "Unknown authentication method.");
        }

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return Error.Validation("connection.endpoint_required", "Endpoint is required.");
        }

        if (endpoint.Trim().Length > MaxEndpointLength)
        {
            return Error.Validation(
                "connection.endpoint_too_long", $"Endpoint must have at most {MaxEndpointLength} characters.");
        }

        if (group is not null && group.Trim().Length > MaxGroupLength)
        {
            return Error.Validation("connection.group_too_long", $"Group must have at most {MaxGroupLength} characters.");
        }

        if (connectTimeoutSeconds is < MinConnectTimeoutSeconds or > MaxConnectTimeoutSeconds)
        {
            return Error.Validation(
                "connection.timeout_out_of_range",
                $"Connection timeout must be between {MinConnectTimeoutSeconds} and {MaxConnectTimeoutSeconds} seconds.");
        }

        return null;
    }

    private static Dictionary<string, string> CopyOptions(IReadOnlyDictionary<string, string>? options) =>
        options is null ? [] : options.ToDictionary(o => o.Key.Trim(), o => o.Value.Trim(), StringComparer.OrdinalIgnoreCase);

    private static Error? ValidateOptions(IReadOnlyDictionary<string, string>? options)
    {
        if (options is null || options.Count == 0)
        {
            return null;
        }

        if (options.Count > MaxProviderOptions)
        {
            return Error.Validation("connection.options_too_many", $"A connection may have at most {MaxProviderOptions} options.");
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in options)
        {
            var name = key?.Trim() ?? string.Empty;
            if (name.Length is 0 or > 40 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') || !char.IsAsciiLetter(name[0]))
            {
                return Error.Validation("connection.option_invalid", "An option name must start with a letter and use only letters, digits, '_', '-' or '.'.");
            }

            if (IsSensitiveOptionKey(name))
            {
                return Error.Validation("connection.option_sensitive", "Options never hold secrets: use the password field, which goes to the secret store.");
            }

            if (!keys.Add(name) || value is null || value.Trim().Length > MaxProviderOptionValueLength)
            {
                return Error.Validation("connection.option_invalid", "An option is repeated or its value is too long.");
            }
        }

        return null;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
