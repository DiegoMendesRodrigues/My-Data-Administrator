using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.Couchbase;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Couchbase;

/// <summary>Users against a real server (ADR-MDA-104): create, give, sign in and remove.</summary>
public sealed class CouchbaseAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task User_IsCreatedUsedAndRemoved()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHBASE", "Couchbase users").Split(';');
        var connector = new CouchbaseConnector(TimeProvider.System);
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], "mda", parts[1], new SecretLease(parts[2].ToCharArray()), false, false, TimeSpan.FromSeconds(15), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var user = "mda_" + Guid.NewGuid().ToString("N")[..12];

        await AccessScenario.ApplyAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, "user", Password: new NewPassword(AccessScenario.Password)));
        await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.GrantRole, user, "user", Role: "ro_admin"));
        var memberships = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildMembershipsCommand());
        Assert.Contains(memberships, m => (string?)m["member_name"] == user && (string?)m["role_name"] == "ro_admin");
        await AccessScenario.SignInAsync(connector, parts[0], "mda", user);
        await AccessScenario.RefusesToCreateAgainAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, "user", Password: new NewPassword("another-Password-1")));
        await AccessScenario.SignInAsync(connector, parts[0], "mda", user);

        await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.DropPrincipal, user, "user"));
        Assert.False(await AccessScenario.HasPrincipalAsync(connector, session, user));
    }
}
