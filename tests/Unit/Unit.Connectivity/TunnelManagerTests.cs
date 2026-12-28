using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Networking;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Engines.Connectivity;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectivity;

public sealed class TunnelManagerTests : IAsyncDisposable
{
    private readonly FakeTunnels _factory = new();
    private readonly KnownHosts _hosts = new();
    private readonly StubSecretStore _secrets = new();
    private readonly StubRepository _profiles = new();
    private readonly ServiceProvider _services;
    private readonly TunnelManager _manager;

    public TunnelManagerTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<IConnectionProfileRepository>(_profiles)
            .AddSingleton<ISshKnownHostRepository>(_hosts)
            .BuildServiceProvider();
        var connector = new StubConnector("stub");
        connector.Descriptor = connector.Descriptor with { Network = new NetworkSupport(NetworkModes.SshForward, true) };
        var registry = new ConnectorRegistry([connector]);
        _manager = new TunnelManager(_services.GetRequiredService<IServiceScopeFactory>(), registry, _secrets, _factory);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _manager.DisposeAsync();
        await _services.DisposeAsync();
    }

    private ConnectionProfile Routed(NetworkRouteKind kind = NetworkRouteKind.Ssh)
    {
        var route = NetworkRoute.Create(
            kind, "bastion", 22, "deploy", SshAuthKind.Password, null, new SecretReference("stub", SecretKeys.New()), null).Value;
        var profile = ConnectionProfile.Create(
            "a", new ConnectorId("stub"), EnvironmentKind.Test, AuthenticationKind.None, "db.internal", null, null, null,
            false, false, 15, DateTimeOffset.UnixEpoch, route: route).Value;
        _profiles.Profiles[profile.Id] = profile;
        return profile;
    }

    private void Trust() => _hosts.Known = new SshKnownHost("bastion", 22, "ssh-ed25519", "abc", DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task AnUnknownServerKeyOpensNothing()
    {
        var acquired = await _manager.AcquireAsync(Routed(), null, Ct);

        Assert.Equal("ssh.host_key_unknown", acquired.Error!.Code);
        Assert.Empty(_factory.Requests);
    }

    [Fact]
    public async Task TheUsesOfAProfileShareOneTunnel_WhichClosesWithTheLast()
    {
        Trust();
        var profile = Routed();

        var first = (await _manager.AcquireAsync(profile, null, Ct)).Value;
        var second = (await _manager.AcquireAsync(profile, null, Ct)).Value;

        var tunnel = Assert.Single(_factory.Tunnels);
        Assert.Equal("abc", _factory.Requests.Single().ExpectedHostKey.Sha256);
        Assert.Equal(tunnel.LocalEndpoint, first.LocalEndpoint);
        Assert.Equal(tunnel.LocalEndpoint, first.Apply(ConnectionOptions.FromProfile(profile, null)).TransportEndpoint);
        Assert.All(_secrets.Leases, l => Assert.Throws<ObjectDisposedException>(() => _ = l.Value));

        await first.DisposeAsync();
        await first.DisposeAsync();
        Assert.False(tunnel.Disposed);
        await second.DisposeAsync();
        Assert.True(tunnel.Disposed);
    }

    [Fact]
    public async Task TypedPasswordsGetATunnelOfTheirOwn()
    {
        Trust();
        var profile = Routed();
        await using var open = (await _manager.AcquireAsync(profile, null, Ct)).Value;

        using var typed = new SecretLease("typed".ToCharArray());
        await using var test = (await _manager.AcquireAsync(profile, new TransportSecrets(typed, null), Ct)).Value;

        Assert.Equal(2, _factory.Tunnels.Count);
    }

    [Fact]
    public async Task ALostTunnelIsOpenedAgain()
    {
        Trust();
        await using var lease = (await _manager.AcquireAsync(Routed(), null, Ct)).Value;
        _factory.Tunnels.Single().IsConnected = false;

        Assert.True((await lease.EnsureOpenAsync(Ct)).IsSuccess);

        Assert.Equal(2, _factory.Tunnels.Count);
        Assert.True(_factory.Tunnels[0].Disposed);
    }

    [Fact]
    public async Task AConnectorWithoutTheKindOfRouteIsRefused()
    {
        var acquired = await _manager.AcquireAsync(Routed(NetworkRouteKind.Socks5), null, Ct);

        Assert.Equal("connection.route_unsupported", acquired.Error!.Code);
    }

    private sealed class FakeTunnels : ITunnelFactory
    {
        public List<SshTunnelRequest> Requests { get; } = [];

        public List<FakeTunnel> Tunnels { get; } = [];

        public Task<Result<ISshTunnel>> OpenAsync(SshTunnelRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var tunnel = new FakeTunnel(new IPEndPoint(IPAddress.Loopback, 40000 + Tunnels.Count));
            Tunnels.Add(tunnel);
            return Task.FromResult<Result<ISshTunnel>>(tunnel);
        }

        public Task<Result<SshHostKey>> ProbeHostKeyAsync(SshServer server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeTunnel(IPEndPoint endpoint) : ISshTunnel
    {
        public IPEndPoint LocalEndpoint { get; } = endpoint;

        public bool IsConnected { get; set; } = true;

        public bool Disposed { get; private set; }

        public event EventHandler? Dropped
        {
            add { }
            remove { }
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class KnownHosts : ISshKnownHostRepository
    {
        public SshKnownHost? Known { get; set; }

        public Task<Result<SshKnownHost?>> GetAsync(string host, int port, CancellationToken cancellationToken) =>
            Task.FromResult<Result<SshKnownHost?>>(Known);

        public Task<Result<IReadOnlyList<SshKnownHost>>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> AddAsync(SshKnownHost host, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<Unit>> RemoveAsync(string host, int port, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
