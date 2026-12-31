using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Connections;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The passwords of a route live in the vault and follow the profile (ADR-MDA-088).</summary>
public sealed class RouteSecretUseCaseTests
{
    private readonly InMemoryConnectionProfileRepository _profiles = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeConnectorRegistry _connectors;

    public RouteSecretUseCaseTests()
    {
        var connector = new FakeConnector("sqlite");
        connector.Descriptor = connector.Descriptor with { Network = new NetworkSupport(NetworkModes.SshForward, true) };
        _connectors = new FakeConnectorRegistry(connector);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly NetworkRouteDto Route = new(
        "Ssh", "bastion", 22, "deploy", "Password", null, new ProxyHopDto("Socks5", "proxy", 1080, "p"));

    private async Task<ConnectionProfileDto> CreateAsync()
    {
        var created = await new CreateConnectionUseCase(_connectors, _profiles, _secrets, _time, NullLogger<CreateConnectionUseCase>.Instance)
            .ExecuteAsync(
                new CreateConnectionRequest(
                    "a", "sqlite", "Test", "None", "file.db", null, null, null, false, false, 15,
                    Route: Route, RouteSecretValue: "ssh-pass", ProxySecretValue: "proxy-pass"),
                Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        return created.Value;
    }

    private UpdateConnectionUseCase Update() => new(_profiles, _connectors, _secrets, _time, NullLogger<UpdateConnectionUseCase>.Instance);

    private static UpdateConnectionRequest Edit(Guid id, NetworkRouteDto? route) =>
        new(id, "a", "Test", "None", "file.db", null, null, SecretUpdate.Keep, null, false, false, 15, Group: null, Route: route);

    [Fact]
    public async Task Create_StoresBothPasswords_AndTheAnswerCarriesNone()
    {
        var created = await CreateAsync();

        Assert.Equal(["proxy-pass", "ssh-pass"], _secrets.Secrets.Values.Order(StringComparer.Ordinal));
        Assert.Equal(Route, created.Route);
    }

    [Fact]
    public async Task Update_KeepsThePasswords_AndRemovingTheRouteDeletesThem()
    {
        var created = await CreateAsync();

        Assert.True((await Update().ExecuteAsync(Edit(created.Id, Route), Ct)).IsSuccess);
        Assert.Equal(2, _secrets.Secrets.Count);

        var direct = await Update().ExecuteAsync(Edit(created.Id, null), Ct);
        Assert.Null(direct.Value.Route);
        Assert.Empty(_secrets.Secrets);
    }

    [Fact]
    public async Task Duplicate_CopiesThePasswords_AndDeleteRemovesOnlyItsOwn()
    {
        var created = await CreateAsync();
        var copy = await new DuplicateConnectionUseCase(_profiles, _secrets, _time, NullLogger<DuplicateConnectionUseCase>.Instance)
            .ExecuteAsync(created.Id, "b", Ct);
        Assert.True(copy.IsSuccess, copy.Error?.Message);
        Assert.Equal(4, _secrets.Secrets.Count);

        var deleted = await new DeleteConnectionUseCase(_profiles, _secrets, _sessions, NullLogger<DeleteConnectionUseCase>.Instance)
            .ExecuteAsync(created.Id, Ct);

        Assert.True(deleted.IsSuccess);
        Assert.Equal(2, _secrets.Secrets.Count);
    }

    [Fact]
    public async Task Update_DoesNotKeepAPassword_ForAnotherSshServerOrProxy()
    {
        foreach (var route in new[]
        {
            Route with { Host = "other" }, Route with { UserName = "root" }, Route with { Proxy = Route.Proxy! with { Host = "other" } },
        })
        {
            var other = await CreateAsync();
            Assert.Equal("connection.secret_other_server", (await Update().ExecuteAsync(Edit(other.Id, route), Ct)).Error?.Code);
        }

        _secrets.Secrets.Clear();
        var created = await CreateAsync();
        var typed = Edit(created.Id, Route with { Host = "other" }) with { RouteSecret = SecretUpdate.Replace, RouteSecretValue = "new" };
        Assert.True((await Update().ExecuteAsync(typed, Ct)).IsSuccess);
        Assert.Equal(["new", "proxy-pass"], _secrets.Secrets.Values.Order(StringComparer.Ordinal));
    }
}
