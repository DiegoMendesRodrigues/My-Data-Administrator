namespace MyDataAdministrator.Application.Contracts.Connections;

/// <summary>Proxy in front of the SSH server, without its password.</summary>
/// <param name="Kind">Name of a <c>ProxyHopKind</c>.</param>
/// <param name="Host">Proxy host.</param>
/// <param name="Port">Proxy port.</param>
/// <param name="UserName">Proxy user.</param>
public sealed record ProxyHopDto(string Kind, string Host, int Port, string? UserName);

/// <summary>Route of a connection, without secrets (ADR-MDA-088).</summary>
/// <param name="Kind">Name of a <c>NetworkRouteKind</c>: <c>Ssh</c> or <c>Socks5</c>.</param>
/// <param name="Host">SSH server or SOCKS5 proxy.</param>
/// <param name="Port">Its port.</param>
/// <param name="UserName">User there.</param>
/// <param name="SshAuth">Name of a <c>SshAuthKind</c>.</param>
/// <param name="PrivateKeyPath">Private key file.</param>
/// <param name="Proxy">Proxy in front of the SSH server.</param>
public sealed record NetworkRouteDto(
    string Kind,
    string Host,
    int Port,
    string? UserName,
    string SshAuth,
    string? PrivateKeyPath,
    ProxyHopDto? Proxy = null);

/// <summary>The key of an SSH server compared with the trusted one.</summary>
/// <param name="Host">Server.</param>
/// <param name="Port">Port.</param>
/// <param name="Status">Name of a <see cref="SshHostKeyStatus"/>.</param>
/// <param name="Algorithm">Key algorithm.</param>
/// <param name="Sha256">SHA-256 of the key.</param>
public sealed record SshHostKeyDto(string Host, int Port, SshHostKeyStatus Status, string Algorithm, string Sha256);

/// <summary>Whether a server key is trusted.</summary>
public enum SshHostKeyStatus
{
    /// <summary>The trusted key.</summary>
    Known,

    /// <summary>No key of this server was trusted yet.</summary>
    Unknown,

    /// <summary>Another key than the trusted one: never accepted.</summary>
    Changed,
}

/// <summary>A trusted SSH server key.</summary>
/// <param name="Host">Server.</param>
/// <param name="Port">Port.</param>
/// <param name="Algorithm">Key algorithm.</param>
/// <param name="Sha256">SHA-256 of the key.</param>
/// <param name="AddedAtUtc">When it was trusted.</param>
public sealed record SshKnownHostDto(string Host, int Port, string Algorithm, string Sha256, DateTimeOffset AddedAtUtc);
