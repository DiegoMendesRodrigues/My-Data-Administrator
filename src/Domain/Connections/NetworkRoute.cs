using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Domain.Connections;

/// <summary>How a connection reaches its server when not directly (ADR-MDA-088).</summary>
public enum NetworkRouteKind
{
    /// <summary>Through an SSH tunnel.</summary>
    Ssh,

    /// <summary>Through a SOCKS5 proxy.</summary>
    Socks5,
}

/// <summary>How the SSH server authenticates the user.</summary>
public enum SshAuthKind
{
    /// <summary>A password.</summary>
    Password,

    /// <summary>A private key file, optionally protected by a passphrase.</summary>
    PrivateKey,
}

/// <summary>Kind of the proxy used to reach the SSH server.</summary>
public enum ProxyHopKind
{
    /// <summary>SOCKS4.</summary>
    Socks4,

    /// <summary>SOCKS5.</summary>
    Socks5,

    /// <summary>HTTP CONNECT.</summary>
    Http,
}

/// <summary>Proxy used to reach the SSH server.</summary>
/// <param name="Kind">Proxy protocol.</param>
/// <param name="Host">Proxy host.</param>
/// <param name="Port">Proxy port.</param>
/// <param name="UserName">Proxy user, if it asks for one.</param>
/// <param name="Secret">Reference to the proxy password in the secret store.</param>
public sealed record ProxyHop(ProxyHopKind Kind, string Host, int Port, string? UserName, SecretReference? Secret);

/// <summary>
/// The route of a connection (ADR-MDA-088). A profile without one connects directly. Secrets are never here: only references
/// to the operating-system secret store.
/// </summary>
/// <param name="Kind">SSH tunnel or SOCKS5 proxy.</param>
/// <param name="Host">SSH server or SOCKS5 proxy host.</param>
/// <param name="Port">Its port.</param>
/// <param name="UserName">User at the SSH server or proxy.</param>
/// <param name="SshAuth">How the SSH server authenticates.</param>
/// <param name="PrivateKeyPath">Absolute path of the private key file.</param>
/// <param name="Secret">Reference to the SSH password, key passphrase or SOCKS password.</param>
/// <param name="Proxy">Proxy in front of the SSH server.</param>
public sealed record NetworkRoute(
    NetworkRouteKind Kind,
    string Host,
    int Port,
    string? UserName,
    SshAuthKind SshAuth,
    string? PrivateKeyPath,
    SecretReference? Secret,
    ProxyHop? Proxy)
{
    /// <summary>Longest host name or user name.</summary>
    public const int MaxHostLength = 253;

    /// <summary>Longest user name.</summary>
    public const int MaxUserLength = 128;

    /// <summary>Longest private key path.</summary>
    public const int MaxKeyPathLength = 1024;

    /// <summary>Builds a route from user input, refusing values that could change the meaning of an address.</summary>
    public static Result<NetworkRoute> Create(
        NetworkRouteKind kind,
        string host,
        int port,
        string? userName,
        SshAuthKind sshAuth,
        string? privateKeyPath,
        SecretReference? secret,
        ProxyHop? proxy)
    {
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(sshAuth))
        {
            return Error.Validation("connection.route_invalid", "Unknown route or authentication kind.");
        }

        var user = string.IsNullOrWhiteSpace(userName) ? null : userName.Trim();
        var keyPath = string.IsNullOrWhiteSpace(privateKeyPath) ? null : privateKeyPath.Trim();
        if (CheckAddress(host, port) is { } address)
        {
            return address;
        }

        if (CheckUser(user) is { } invalidUser)
        {
            return invalidUser;
        }

        if (kind == NetworkRouteKind.Ssh)
        {
            if (user is null)
            {
                return Error.Validation("connection.route_user_required", "The SSH user is required.");
            }

            if (sshAuth == SshAuthKind.PrivateKey
                && (keyPath is null || keyPath.Length > MaxKeyPathLength || !Path.IsPathFullyQualified(keyPath)))
            {
                return Error.Validation("connection.route_key_invalid", "The private key needs an absolute file path.");
            }
        }
        else if (proxy is not null)
        {
            return Error.Validation("connection.route_invalid", "A SOCKS5 route cannot have another proxy in front.");
        }

        if (proxy is not null)
        {
            if (!Enum.IsDefined(proxy.Kind))
            {
                return Error.Validation("connection.route_invalid", "Unknown proxy kind.");
            }

            var proxyUser = string.IsNullOrWhiteSpace(proxy.UserName) ? null : proxy.UserName.Trim();
            if ((CheckAddress(proxy.Host, proxy.Port) ?? CheckUser(proxyUser)) is { } invalidProxy)
            {
                return invalidProxy;
            }

            proxy = proxy with { Host = proxy.Host.Trim(), UserName = proxyUser };
        }

        return new NetworkRoute(
            kind, host.Trim(), port, user,
            kind == NetworkRouteKind.Ssh ? sshAuth : SshAuthKind.Password,
            kind == NetworkRouteKind.Ssh && sshAuth == SshAuthKind.PrivateKey ? keyPath : null,
            secret, proxy);
    }

    /// <summary>The same route without any secret reference.</summary>
    public NetworkRoute WithoutSecrets() => this with { Secret = null, Proxy = Proxy is null ? null : Proxy with { Secret = null } };

    private static Error? CheckAddress(string? host, int port)
    {
        var text = host?.Trim() ?? string.Empty;
        if (text.Length is 0 or > MaxHostLength
            || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is ';' or '=' or '\'' or '"' or '@' or '/' or '\\'))
        {
            return Error.Validation("connection.route_host_invalid", "The host of the route is not valid.");
        }

        return port is < 1 or > 65535
            ? Error.Validation("connection.route_port_invalid", "The port of the route must be between 1 and 65535.")
            : null;
    }

    private static Error? CheckUser(string? user) =>
        user is not null && (user.Length > MaxUserLength || user.Any(char.IsControl))
            ? Error.Validation("connection.route_user_invalid", "The user of the route is not valid.")
            : null;
}
