namespace MyDataAdministrator.Application.Contracts.Connections;

/// <summary>A connection profile as shown to the user, without secrets.</summary>
/// <param name="Id">Profile identifier.</param>
/// <param name="Name">Display name.</param>
/// <param name="ConnectorId">Connector identifier.</param>
/// <param name="Environment">Environment name.</param>
/// <param name="Authentication">Authentication method name.</param>
/// <param name="Endpoint">Server address, file path or endpoint.</param>
/// <param name="DatabaseOrCatalog">Default database or catalog.</param>
/// <param name="UserName">User name.</param>
/// <param name="ReadOnly">Whether the profile is read-only.</param>
/// <param name="RequireTls">Whether validated TLS is required.</param>
/// <param name="ConnectTimeoutSeconds">Connection timeout, in seconds.</param>
/// <param name="HasStoredSecret">Whether a secret is stored for the profile.</param>
/// <param name="Group">Folder the profile is listed under, if any.</param>
/// <param name="ProviderOptions">Connector-specific options, never secrets.</param>
/// <param name="Route">SSH tunnel or proxy, without secrets.</param>
public sealed record ConnectionProfileDto(
    Guid Id,
    string Name,
    string ConnectorId,
    string Environment,
    string Authentication,
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    bool ReadOnly,
    bool RequireTls,
    int ConnectTimeoutSeconds,
    bool HasStoredSecret,
    string? Group = null,
    IReadOnlyDictionary<string, string>? ProviderOptions = null,
    NetworkRouteDto? Route = null);

/// <summary>
/// Request to create a profile. <see cref="SecretValue"/> is consumed immediately by the use case,
/// sent to the secret store and never logged or persisted (DADS §8.1).
/// </summary>
/// <param name="Name">Display name.</param>
/// <param name="ConnectorId">Connector identifier.</param>
/// <param name="Environment">Environment name, e.g. <c>Production</c>.</param>
/// <param name="Authentication">Authentication method name, e.g. <c>UsernamePassword</c>.</param>
/// <param name="Endpoint">Server address, file path or endpoint.</param>
/// <param name="DatabaseOrCatalog">Default database or catalog.</param>
/// <param name="UserName">User name.</param>
/// <param name="SecretValue">Password or token, if any.</param>
/// <param name="ReadOnly">Whether the profile is read-only.</param>
/// <param name="RequireTls">Whether validated TLS is required.</param>
/// <param name="ConnectTimeoutSeconds">Connection timeout, in seconds.</param>
/// <param name="Group">Folder the profile is listed under, if any.</param>
/// <param name="ProviderOptions">Connector-specific options, never secrets.</param>
/// <param name="Route">SSH tunnel or proxy (ADR-MDA-088).</param>
/// <param name="RouteSecretValue">SSH password, key passphrase or SOCKS password.</param>
/// <param name="ProxySecretValue">Password of the proxy in front of the SSH server.</param>
public sealed record CreateConnectionRequest(
    string Name,
    string ConnectorId,
    string Environment,
    string Authentication,
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    string? SecretValue,
    bool ReadOnly,
    bool RequireTls,
    int ConnectTimeoutSeconds,
    string? Group = null,
    IReadOnlyDictionary<string, string>? ProviderOptions = null,
    NetworkRouteDto? Route = null,
    string? RouteSecretValue = null,
    string? ProxySecretValue = null)
{
    /// <summary>Never reveals the secret.</summary>
    public override string ToString() =>
        $"CreateConnectionRequest {{ Name = {Name}, ConnectorId = {ConnectorId}, Environment = {Environment}, " +
        $"Endpoint = {Endpoint}, HasSecret = {!string.IsNullOrEmpty(SecretValue)} }}";
}

/// <summary>What an update does with the stored secret.</summary>
public enum SecretUpdate
{
    /// <summary>Keep the stored secret, if any.</summary>
    Keep,

    /// <summary>Store <see cref="UpdateConnectionRequest.SecretValue"/> in place of the old secret.</summary>
    Replace,

    /// <summary>Delete the stored secret.</summary>
    Clear,
}

/// <summary>
/// Request to edit a profile (RF-MDA-001). The connector cannot change. <see cref="SecretValue"/>
/// is used only with <see cref="SecretUpdate.Replace"/>, and never logged or persisted.
/// </summary>
/// <param name="Id">Profile identifier.</param>
/// <param name="Name">Display name.</param>
/// <param name="Environment">Environment name.</param>
/// <param name="Authentication">Authentication method name.</param>
/// <param name="Endpoint">Server address, file path or endpoint.</param>
/// <param name="DatabaseOrCatalog">Default database or catalog.</param>
/// <param name="UserName">User name.</param>
/// <param name="Secret">What to do with the stored secret.</param>
/// <param name="SecretValue">New password or token, with <see cref="SecretUpdate.Replace"/>.</param>
/// <param name="ReadOnly">Whether the profile is read-only.</param>
/// <param name="RequireTls">Whether validated TLS is required.</param>
/// <param name="ConnectTimeoutSeconds">Connection timeout, in seconds.</param>
/// <param name="Group">Folder the profile is listed under, if any.</param>
/// <param name="ProviderOptions">Connector-specific options; the update replaces the whole set.</param>
/// <param name="Route">SSH tunnel or proxy; the update replaces it, and null removes it with its secrets.</param>
/// <param name="RouteSecret">What to do with the stored route password or passphrase.</param>
/// <param name="RouteSecretValue">New one, with <see cref="SecretUpdate.Replace"/>.</param>
/// <param name="ProxySecret">What to do with the stored proxy password.</param>
/// <param name="ProxySecretValue">New one, with <see cref="SecretUpdate.Replace"/>.</param>
public sealed record UpdateConnectionRequest(
    Guid Id,
    string Name,
    string Environment,
    string Authentication,
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    SecretUpdate Secret,
    string? SecretValue,
    bool ReadOnly,
    bool RequireTls,
    int ConnectTimeoutSeconds,
    string? Group,
    IReadOnlyDictionary<string, string>? ProviderOptions = null,
    NetworkRouteDto? Route = null,
    SecretUpdate RouteSecret = SecretUpdate.Keep,
    string? RouteSecretValue = null,
    SecretUpdate ProxySecret = SecretUpdate.Keep,
    string? ProxySecretValue = null)
{
    /// <summary>Never reveals the secret.</summary>
    public override string ToString() =>
        $"UpdateConnectionRequest {{ Id = {Id}, Name = {Name}, Environment = {Environment}, Endpoint = {Endpoint}, Secret = {Secret} }}";
}

/// <summary>Outcome of a connection test. A failed test is a normal outcome, not an error.</summary>
/// <param name="Succeeded">Whether the connection succeeded.</param>
/// <param name="ServerIdentity">Server identity, on success.</param>
/// <param name="ServerVersion">Server version, on success.</param>
/// <param name="LatencyMilliseconds">Connection time, on success.</param>
/// <param name="ErrorCode">Error code, on failure.</param>
/// <param name="ErrorMessage">Error message, on failure.</param>
public sealed record ConnectionTestDto(
    bool Succeeded,
    string? ServerIdentity,
    string? ServerVersion,
    long? LatencyMilliseconds,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>A connector offered for new connections.</summary>
/// <param name="Id">Connector ID stored in profiles.</param>
/// <param name="DisplayName">Name shown to the user.</param>
/// <param name="Family">Family (Relational, Document...).</param>
/// <param name="AuthenticationKinds">Names of the supported <c>AuthenticationKind</c> values.</param>
/// <param name="Tls">TLS settings the connector accepts; none when it has no such settings.</param>
/// <param name="ProviderOptionKeys">Keys of the connector-specific options the profile may carry.</param>
/// <param name="VacuumTable">Whether a table can be vacuumed.</param>
/// <param name="VacuumDatabase">Whether the database can be vacuumed.</param>
/// <param name="AccessRead">Whether users and roles can be seen.</param>
/// <param name="HasSchemas">Whether objects are organized in schemas.</param>
/// <param name="SchemaFolders">Folders shown even when empty.</param>
/// <param name="CatalogFolders">Folders of the server catalog (ADR-MDA-071).</param>
/// <param name="Monitoring">Whether sessions and locks can be seen.</param>
/// <param name="Debugging">Whether routines can be debugged.</param>
public sealed record ConnectorDto(
    string Id,
    string DisplayName,
    string Family,
    IReadOnlyList<string> AuthenticationKinds,
    IReadOnlyList<string>? ProviderOptionKeys = null,
    MyDataAdministrator.Application.Abstractions.Connectors.TlsSupport? Tls = null,
    bool VacuumTable = false,
    bool VacuumDatabase = false,
    bool AccessRead = false,
    bool HasSchemas = false,
    IReadOnlyList<MyDataAdministrator.Application.Abstractions.Connectors.SchemaFolder>? SchemaFolders = null,
    IReadOnlyList<MyDataAdministrator.Application.Contracts.Catalog.CatalogFolder>? CatalogFolders = null,
    bool Monitoring = false,
    bool Debugging = false)
{
    /// <summary>Set when the connector can open other databases of the server (ADR-MDA-072): the one used by default.</summary>
    public string? DefaultDatabase { get; init; }

    /// <summary>Whether a tunnel or proxy can be used (ADR-MDA-088).</summary>
    public MyDataAdministrator.Application.Abstractions.Connectors.NetworkModes Network { get; init; }

    /// <summary>Whether schemas can be created and dropped (ADR-MDA-093).</summary>
    public bool SchemaActions { get; init; }

    /// <summary>Kinds of objects that can be dropped from the explorer (ADR-MDA-093).</summary>
    public IReadOnlyList<MyDataAdministrator.Domain.Databases.DatabaseObjectKind> DroppableKinds { get; init; } = [];

    /// <summary>Kinds of objects whose definition can be opened for editing.</summary>
    public IReadOnlyList<MyDataAdministrator.Domain.Databases.DatabaseObjectKind> EditableKinds { get; init; } = [];

    /// <summary>What can be set in a sequence (ADR-MDA-093).</summary>
    public MyDataAdministrator.Application.Contracts.Admin.SequenceOptions Sequences { get; init; }

    /// <summary>Models of new functions and procedures, in the dialect of the database.</summary>
    public IReadOnlyDictionary<MyDataAdministrator.Domain.Databases.DatabaseObjectKind, string> RoutineTemplates { get; init; } =
        new Dictionary<MyDataAdministrator.Domain.Databases.DatabaseObjectKind, string>();

    /// <summary>Whether materialized views can be refreshed.</summary>
    public bool RefreshesViews { get; init; }

    /// <summary>Addresses registered on this computer (ODBC, ADR-MDA-090); null when the address is typed.</summary>
    public IReadOnlyList<string>? Sources { get; init; }
}
