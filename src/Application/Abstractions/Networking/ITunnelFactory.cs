using System.Net;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Application.Abstractions.Networking;

/// <summary>A server key, as shown to the user.</summary>
/// <param name="Algorithm">Key algorithm.</param>
/// <param name="Sha256">SHA-256 of the key, in Base64 without padding.</param>
public sealed record SshHostKey(string Algorithm, string Sha256);

/// <summary>Where the tunnel leads.</summary>
public abstract record TunnelTarget
{
    /// <summary>One host and port, as seen from the SSH server.</summary>
    public sealed record Forward(string Host, int Port) : TunnelTarget;

    /// <summary>Any host: the local port is a SOCKS proxy.</summary>
    public sealed record Dynamic : TunnelTarget;
}

/// <summary>Proxy in front of the SSH server, with its password.</summary>
/// <param name="Kind">Proxy protocol.</param>
/// <param name="Host">Proxy host.</param>
/// <param name="Port">Proxy port.</param>
/// <param name="UserName">Proxy user.</param>
/// <param name="Secret">Proxy password, owned by the caller.</param>
public sealed record SshProxyRequest(ProxyHopKind Kind, string Host, int Port, string? UserName, SecretLease? Secret);

/// <summary>The SSH server to reach.</summary>
/// <param name="Host">Server host.</param>
/// <param name="Port">Server port.</param>
/// <param name="Proxy">Proxy in front of it.</param>
/// <param name="ConnectTimeout">Connection timeout.</param>
public sealed record SshServer(string Host, int Port, SshProxyRequest? Proxy, TimeSpan ConnectTimeout);

/// <summary>Everything needed to open one tunnel. Built per attempt; never persisted.</summary>
/// <param name="Server">SSH server.</param>
/// <param name="UserName">SSH user.</param>
/// <param name="Authentication">Password or private key.</param>
/// <param name="PrivateKeyPath">Private key file.</param>
/// <param name="Secret">Password or passphrase, owned by the caller.</param>
/// <param name="ExpectedHostKey">The only server key accepted.</param>
/// <param name="Target">Where the tunnel leads.</param>
public sealed record SshTunnelRequest(
    SshServer Server,
    string UserName,
    SshAuthKind Authentication,
    string? PrivateKeyPath,
    SecretLease? Secret,
    SshHostKey ExpectedHostKey,
    TunnelTarget Target);

/// <summary>An open tunnel.</summary>
public interface ISshTunnel : IAsyncDisposable
{
    /// <summary>Local end of the tunnel, always on the loopback address.</summary>
    IPEndPoint LocalEndpoint { get; }

    /// <summary>Whether the SSH connection is still up.</summary>
    bool IsConnected { get; }

    /// <summary>Raised once when the SSH connection is lost.</summary>
    event EventHandler? Dropped;
}

/// <summary>Opens SSH tunnels. It never decides whether a server key is trusted: the caller says which one is.</summary>
public interface ITunnelFactory
{
    /// <summary>Opens a tunnel.</summary>
    Task<Result<ISshTunnel>> OpenAsync(SshTunnelRequest request, CancellationToken cancellationToken);

    /// <summary>Reads the key the server presents, without authenticating.</summary>
    Task<Result<SshHostKey>> ProbeHostKeyAsync(SshServer server, CancellationToken cancellationToken);
}
