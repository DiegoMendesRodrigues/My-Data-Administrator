using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.CouchDb;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.CouchDb;

/// <summary>Users against a real server (ADR-MDA-104): create, give, sign in and remove.</summary>
public sealed class CouchDbAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task User_IsCreatedUsedAndRemoved()
    {
        var parts = TestServers.ConnectionString("MDA_TEST_COUCHDB", "CouchDB users").Split(';');
        var connector = new CouchDbConnector(TimeProvider.System);
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], null, parts[1], new SecretLease(parts[2].ToCharArray()), false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var user = "mda_" + Guid.NewGuid().ToString("N")[..12];
        var database = user + "_db";
        var created = await connector.ContainerAdmin.ApplyAsync(session, new ContainerAction(ContainerActionKind.CreateDatabase, string.Empty) { Name = database }, Ct);
        Assert.True(created.IsSuccess, created.Error?.Message);
        try
        {
            await AccessScenario.ApplyAsync(connector, session,
                new AccessChange(AccessChangeKind.CreatePrincipal, user, "user", Password: new NewPassword(AccessScenario.Password)));
            await AccessScenario.ApplyAsync(connector, session,
                new AccessChange(AccessChangeKind.GrantRole, user, "user", Role: "readers"),
                new AccessChange(AccessChangeKind.GrantPrivilege, user, "user", ObjectType: "database", Object: database, Privilege: "MEMBER"));
            var grants = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildPrivilegesCommand(user, "user"));
            Assert.Contains(grants, g => (string?)g["object_name"] == database);
            await AccessScenario.SignInAsync(connector, parts[0], database, user);

            // The administrator that signs in already exists: creating it again must not change its password.
            await AccessScenario.RefusesToCreateAgainAsync(connector, session, new AccessChange(
                AccessChangeKind.CreatePrincipal, parts[1], "user", Options: new PrincipalOptions(CanLogin: true, Superuser: true),
                Password: new NewPassword("another-Password-1")));

            await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.DropPrincipal, user, "user"));
            Assert.False(await AccessScenario.HasPrincipalAsync(connector, session, user));
        }
        finally
        {
            await connector.ContainerAdmin.ApplyAsync(session, new ContainerAction(ContainerActionKind.DropDatabase, "table/" + database), CancellationToken.None);
        }
    }
}
