using System.Net;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Tests and opens connections for one connector.</summary>
public interface IConnectionFactory
{
    /// <summary>Connects, reads the server identity and disconnects.</summary>
    Task<Result<ConnectionTestInfo>> TestAsync(ConnectionOptions options, CancellationToken cancellationToken);

    /// <summary>Opens a session. The caller owns and disposes it.</summary>
    Task<Result<IDatabaseSession>> OpenAsync(ConnectionOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Where a tunnel for these options leads: one host and port, or any host for connectors that use a SOCKS proxy. Connectors
    /// without routes refuse.
    /// </summary>
    Result<TunnelTarget> TunnelTargetFor(ConnectionOptions options) =>
        Error.Unsupported("connection.route_unsupported", "This connector does not support a tunnel or proxy.");
}

/// <summary>Result of a successful connection test.</summary>
/// <param name="ServerIdentity">Server name or identity.</param>
/// <param name="ServerVersion">Server version, if known.</param>
/// <param name="Latency">Time taken to connect.</param>
public sealed record ConnectionTestInfo(string ServerIdentity, string? ServerVersion, TimeSpan Latency);

/// <summary>Everything a connector needs to connect. Built per attempt; never persisted.</summary>
/// <param name="Endpoint">Server address, file path or service endpoint.</param>
/// <param name="DatabaseOrCatalog">Default database or catalog.</param>
/// <param name="UserName">User name, if any.</param>
/// <param name="Secret">Lease on the password or token; owned by the caller.</param>
/// <param name="ReadOnly">Whether the profile is read-only.</param>
/// <param name="RequireTls">Whether validated TLS is required.</param>
/// <param name="ConnectTimeout">Connection timeout.</param>
/// <param name="ProviderOptions">Connector-specific options, without secrets.</param>
public sealed record ConnectionOptions(
    string Endpoint,
    string? DatabaseOrCatalog,
    string? UserName,
    SecretLease? Secret,
    bool ReadOnly,
    bool RequireTls,
    TimeSpan ConnectTimeout,
    IReadOnlyDictionary<string, string> ProviderOptions)
{
    /// <summary>Profile the options come from; empty when the connector is used without a saved profile.</summary>
    public ConnectionId ConnectionId { get; init; }

    /// <summary>Whether <see cref="Secret"/> is an access token from a cloud identity and not a password (ADR-MDA-031).</summary>
    public bool UsesAccessToken { get; init; }

    /// <summary>
    /// Where to connect instead of <see cref="Endpoint"/>, the local end of a tunnel (ADR-MDA-088). <see cref="Endpoint"/> still
    /// names the server, for TLS verification and identity.
    /// </summary>
    public IPEndPoint? TransportEndpoint { get; init; }

    /// <summary>SOCKS5 proxy to connect through.</summary>
    public Uri? SocksProxy { get; init; }

    /// <summary>User of the SOCKS5 proxy.</summary>
    public string? SocksUserName { get; init; }

    /// <summary>Password of the SOCKS5 proxy, owned by the caller.</summary>
    public SecretLease? SocksSecret { get; init; }

    /// <summary>Whether the settings check the server name in its certificate.</summary>
    public bool VerifiesServerName => ProviderOptions.GetValueOrDefault(TlsOptionKeys.Mode) is { } mode
        ? TlsModes.Validates(mode)
        : RequireTls;

    /// <summary>The refusal of full verification through a tunnel, for drivers that cannot check the real server name.</summary>
    public static Error VerifyFullUnsupportedThroughTunnel { get; } = Error.Unsupported(
        "tls.verify_full_tunnel_unsupported",
        "This driver cannot check the server name through a tunnel; turn off full TLS verification or connect directly.");

    /// <summary>The refusal of a route for an address that names several servers.</summary>
    public static Error RouteNeedsOneServer { get; } = Error.Unsupported(
        "connection.route_single_server", "A tunnel reaches one server: clusters and sentinel are not supported.");

    /// <summary>Builds options from a profile and an optional secret lease.</summary>
    public static ConnectionOptions FromProfile(ConnectionProfile profile, SecretLease? secret)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new ConnectionOptions(
            profile.Endpoint,
            profile.DatabaseOrCatalog,
            profile.UserName,
            secret,
            profile.ReadOnly,
            profile.RequireTls,
            TimeSpan.FromSeconds(profile.ConnectTimeoutSeconds),
            new Dictionary<string, string>(profile.ProviderOptions))
        {
            ConnectionId = profile.Id,
            UsesAccessToken = profile.Authentication is AuthenticationKind.ExternalIdentity or AuthenticationKind.Token,
        };
    }

    /// <summary>Never reveals the secret.</summary>
    public override string ToString() =>
        $"ConnectionOptions {{ Endpoint = {Endpoint}, DatabaseOrCatalog = {DatabaseOrCatalog}, " +
        $"UserName = {UserName}, HasSecret = {Secret is not null}, ReadOnly = {ReadOnly}, " +
        $"RequireTls = {RequireTls}, ConnectTimeout = {ConnectTimeout}, Tunnelled = {TransportEndpoint is not null || SocksProxy is not null} }}";
}
