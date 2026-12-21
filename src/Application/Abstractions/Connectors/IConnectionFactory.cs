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
        $"RequireTls = {RequireTls}, ConnectTimeout = {ConnectTimeout} }}";
}
