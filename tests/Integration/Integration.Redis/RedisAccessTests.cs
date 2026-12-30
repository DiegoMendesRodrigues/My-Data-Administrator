using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Redis;

/// <summary>Users against a real server (ADR-MDA-104): create, give, sign in and remove.</summary>
public sealed class RedisAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("MDA_TEST_REDIS", "redis")]
    [InlineData("MDA_TEST_VALKEY", "valkey")]
    public async Task User_IsCreatedUsedAndRemoved(string variable, string kind)
    {
        var endpoint = TestServers.ConnectionString(variable, "users of " + kind);
        IDatabaseConnector connector = kind == "redis" ? new RedisConnector(TimeProvider.System) : new ValkeyConnector(TimeProvider.System);
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var user = "mda_" + Guid.NewGuid().ToString("N")[..12];

        await AccessScenario.ApplyAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, Password: new NewPassword(AccessScenario.Password)),
            new AccessChange(AccessChangeKind.GrantPrivilege, user, ObjectType: "global", Object: "*", Privilege: "@all"),
            new AccessChange(AccessChangeKind.GrantPrivilege, user, ObjectType: "key", Object: "*", Privilege: "ACCESS"));
        var grants = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildPrivilegesCommand(user, null));
        Assert.Contains(grants, g => (string?)g["object_type"] == "key");
        await AccessScenario.SignInAsync(connector, endpoint, null, user);
        await AccessScenario.RefusesToCreateAgainAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, Password: new NewPassword("another-Password-1")));
        await AccessScenario.SignInAsync(connector, endpoint, null, user);

        await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.DropPrincipal, user));
        Assert.False(await AccessScenario.HasPrincipalAsync(connector, session, user));
    }
}
