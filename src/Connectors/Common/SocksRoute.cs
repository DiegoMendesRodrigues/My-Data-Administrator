using System.Net;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>The SOCKS5 route of a connection (ADR-MDA-088) for the connectors that talk HTTP.</summary>
public static class SocksRoute
{
    /// <summary>
    /// The proxy of the options; null for a direct connection. Unlike <see cref="WebProxy"/> it never bypasses local addresses:
    /// through a tunnel, "localhost" is the far end, and going direct would send the credentials to this computer.
    /// </summary>
    public static IWebProxy? Proxy(ConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.SocksProxy is not { } address)
        {
            return null;
        }

        NetworkCredential? credentials = null;
        if (options.SocksUserName is { } user)
        {
            var password = options.SocksSecret is { IsDisposed: false } secret ? new string(secret.Value.Span) : string.Empty;
            credentials = new NetworkCredential(user, password);
        }

        return new AlwaysProxy(address) { Credentials = credentials };
    }

    private sealed class AlwaysProxy(Uri address) : IWebProxy
    {
        public ICredentials? Credentials { get; set; }

        public Uri GetProxy(Uri destination) => address;

        public bool IsBypassed(Uri host) => false;
    }
}
