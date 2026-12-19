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
        string? group)
    {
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

    /// <summary>Whether a secret is stored for this profile.</summary>
    public bool HasStoredSecret => Secret is not null;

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
        string? group = null)
    {
        var error = Validate(name, connectorId, environment, authentication, endpoint, connectTimeoutSeconds, group);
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
            NullIfBlank(group));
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
        string? group = null)
    {
        var error = Validate(name, connectorId, environment, authentication, endpoint, connectTimeoutSeconds, group);
        if (error is not null)
        {
            throw new ArgumentException($"Persisted connection profile is invalid: {error.Code}.");
        }

        return new ConnectionProfile(
            id, name, connectorId, environment, authentication, endpoint, databaseOrCatalog, userName,
            secret, readOnly, requireTls, connectTimeoutSeconds, createdAtUtc, updatedAtUtc, NullIfBlank(group));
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
        DateTimeOffset nowUtc)
    {
        var error = Validate(name, ConnectorId, environment, authentication, endpoint, connectTimeoutSeconds, group);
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
            secret: null, ReadOnly, RequireTls, ConnectTimeoutSeconds, nowUtc, Group);

    /// <summary>Replaces the secret reference, e.g. after the user changes the password.</summary>
    public void ReplaceSecret(SecretReference? secret, DateTimeOffset nowUtc)
    {
        Secret = secret;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    /// <summary>Builds the immutable context used by connectors and safety checks.</summary>
    public ConnectionContext ToContext() =>
        new(Id, ConnectorId, Environment, ReadOnly, DatabaseOrCatalog);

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

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
