using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Connections;

/// <summary>
/// Where the stored passwords of a profile go. A password was saved for one server and one user: when the form names another, it is
/// asked for again instead of being sent there.
/// </summary>
internal sealed record SecretDestination(string Endpoint, string? UserName, NetworkRoute? Route, string Options)
{
    private static readonly HashSet<string> TlsKeys = new(
        [TlsOptionKeys.Mode, TlsOptionKeys.Ca, TlsOptionKeys.Certificate, TlsOptionKeys.Key], StringComparer.OrdinalIgnoreCase);

    /// <summary>The destination of the password of the database. Other options count too: some of them carry a port or a server.</summary>
    public static SecretDestination Of(ConnectionProfile profile) => new(
        profile.Endpoint,
        profile.UserName,
        profile.Route is { } route ? route.WithoutSecrets() with { SshAuth = default, PrivateKeyPath = null } : null,
        string.Join('\0', profile.ProviderOptions
            .Where(o => !TlsKeys.Contains(o.Key))
            .OrderBy(o => o.Key, StringComparer.Ordinal)
            .Select(o => o.Key + "=" + o.Value)));

    /// <summary>Whether the stored password of the route still goes to the same SSH server or proxy, user and way to sign in.</summary>
    public static bool SameRoute(NetworkRoute? saved, NetworkRoute? edited) =>
        saved is not null && edited is not null
        && (saved.Kind, saved.Host, saved.Port, saved.UserName, saved.SshAuth) == (edited.Kind, edited.Host, edited.Port, edited.UserName, edited.SshAuth);

    /// <summary>Whether the stored password of the proxy still goes to the same proxy and user.</summary>
    public static bool SameProxy(ProxyHop? saved, ProxyHop? edited) =>
        saved is not null && edited is not null && saved with { Secret = null } == edited with { Secret = null };
}
