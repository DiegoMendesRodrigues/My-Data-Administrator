namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>Ways a connector can reach its server through a route (ADR-MDA-088).</summary>
[Flags]
public enum NetworkModes
{
    /// <summary>Only direct connections.</summary>
    None = 0,

    /// <summary>A local port that forwards to one host and port of the server.</summary>
    SshForward = 1,

    /// <summary>A SOCKS5 proxy the connector or its driver uses.</summary>
    Socks5 = 2,
}

/// <summary>What a connector can do with a connection route.</summary>
/// <param name="Modes">Supported ways.</param>
/// <param name="VerifyFullThroughTunnel">
/// Whether the driver can still check the real server name while connecting to the local end of a tunnel. When it cannot, full
/// verification is refused through a tunnel instead of being weakened.
/// </param>
public sealed record NetworkSupport(NetworkModes Modes, bool VerifyFullThroughTunnel)
{
    /// <summary>A connector without routes.</summary>
    public static NetworkSupport None { get; } = new(NetworkModes.None, false);
}
