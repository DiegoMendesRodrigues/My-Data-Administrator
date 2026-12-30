using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.Cassandra;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.Cassandra;

/// <summary>Users against a real server (ADR-MDA-104): create, give, sign in and remove.</summary>
public sealed class CassandraAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Role_IsCreatedUsedAndRemoved()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_CASSANDRA", "Cassandra roles").Split(';');
        var connector = new CassandraConnector(TimeProvider.System);
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], null, parts[1], new SecretLease(parts[2].ToCharArray()), false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var user = "mda_" + Guid.NewGuid().ToString("N")[..12];
        var group = user + "_g";
        var options = new PrincipalOptions(CanLogin: true);

        await AccessScenario.ApplyAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, Options: options, Password: new NewPassword(AccessScenario.Password)),
            new AccessChange(AccessChangeKind.CreatePrincipal, group, Options: new PrincipalOptions(CanLogin: false)),
            new AccessChange(AccessChangeKind.GrantRole, user, Role: group),
            new AccessChange(AccessChangeKind.GrantPrivilege, user, ObjectType: "global", Object: "*", Privilege: "SELECT"));
        var grants = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildPrivilegesCommand(user, null));
        Assert.Contains(grants, g => (string?)g["privilege"] == "SELECT");
        var memberships = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildMembershipsCommand());
        Assert.Contains(memberships, m => (string?)m["role_name"] == group);
        await AccessScenario.SignInAsync(connector, parts[0], null, user);

        await AccessScenario.ApplyAsync(connector, session,
            new AccessChange(AccessChangeKind.DropPrincipal, user), new AccessChange(AccessChangeKind.DropPrincipal, group));
        Assert.False(await AccessScenario.HasPrincipalAsync(connector, session, user));
    }
}
