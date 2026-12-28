using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Domain;

public sealed class NetworkRouteTests
{
    private static NetworkRoute Ssh(SecretReference? secret = null, ProxyHop? proxy = null) =>
        NetworkRoute.Create(NetworkRouteKind.Ssh, "bastion", 22, "deploy", SshAuthKind.Password, null, secret, proxy).Value;

    [Theory]
    [InlineData("", 22, "u", "connection.route_host_invalid")]
    [InlineData("host;x", 22, "u", "connection.route_host_invalid")]
    [InlineData("user@host", 22, "u", "connection.route_host_invalid")]
    [InlineData("host", 0, "u", "connection.route_port_invalid")]
    [InlineData("host", 65536, "u", "connection.route_port_invalid")]
    [InlineData("host", 22, " ", "connection.route_user_required")]
    public void Create_RefusesBadInput(string host, int port, string user, string code) =>
        Assert.Equal(code, NetworkRoute.Create(NetworkRouteKind.Ssh, host, port, user, SshAuthKind.Password, null, null, null).Error!.Code);

    [Fact]
    public void Create_APrivateKeyNeedsAnAbsolutePath() =>
        Assert.Equal(
            "connection.route_key_invalid",
            NetworkRoute.Create(NetworkRouteKind.Ssh, "host", 22, "u", SshAuthKind.PrivateKey, "key", null, null).Error!.Code);

    [Fact]
    public void Create_ASocksRouteTakesNoSecondProxy() =>
        Assert.Equal(
            "connection.route_invalid",
            NetworkRoute.Create(NetworkRouteKind.Socks5, "proxy", 1080, null, SshAuthKind.Password, null, null,
                new ProxyHop(ProxyHopKind.Http, "other", 8080, null, null)).Error!.Code);

    [Fact]
    public void Duplicate_KeepsTheRouteWithoutItsSecrets()
    {
        var secret = new SecretReference("s", Guid.NewGuid().ToString());
        var proxy = new ProxyHop(ProxyHopKind.Socks5, "proxy", 1080, "p", new SecretReference("s", Guid.NewGuid().ToString()));
        var profile = ConnectionProfile.Create(
            "a", new ConnectorId("postgresql"), EnvironmentKind.Test, AuthenticationKind.None, "db", null, null, null,
            false, false, 15, DateTimeOffset.UnixEpoch, route: Ssh(secret, proxy)).Value;
        Assert.Equal(2, profile.AllSecrets.Count());

        var copy = profile.Duplicate("b", DateTimeOffset.UnixEpoch).Value;

        Assert.Equal(profile.Route!.WithoutSecrets(), copy.Route);
        Assert.Empty(copy.AllSecrets);
    }
}
