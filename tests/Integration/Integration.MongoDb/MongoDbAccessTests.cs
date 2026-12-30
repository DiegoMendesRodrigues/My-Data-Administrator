using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.MongoDb;

/// <summary>Users against a real server (ADR-MDA-104): create, give, sign in and remove.</summary>
public sealed class MongoDbAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("MDA_TEST_MONGODB", "mongodb")]
    [InlineData("MDA_TEST_FERRETDB", "ferretdb")]
    public async Task User_IsCreatedUsedAndRemoved(string variable, string kind)
    {
        var endpoint = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(endpoint))
        {
            // FerretDB is best effort in CI (its image may not start), so it is skipped even where servers are required.
            if (kind == "ferretdb")
            {
                Assert.Skip(variable + " is not set: no FerretDB server.");
            }

            endpoint = TestServers.ConnectionString(variable, "users of " + kind);
        }

        IDatabaseConnector connector = kind == "mongodb" ? new MongoDbConnector(TimeProvider.System) : new FerretDbConnector(TimeProvider.System);
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(endpoint, null, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;
        var user = "admin.mda_" + Guid.NewGuid().ToString("N")[..12];

        await AccessScenario.ApplyAsync(connector, session,
            new AccessChange(AccessChangeKind.CreatePrincipal, user, "user", Password: new NewPassword(AccessScenario.Password)));
        Assert.True(await AccessScenario.HasPrincipalAsync(connector, session, user));
        if (kind == "mongodb")
        {
            await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.GrantRole, user, "user", Role: "admin.readAnyDatabase"));
            await AccessScenario.SignInAsync(connector, endpoint, null, user[6..]);
            var grants = await AccessScenario.ReadAsync(connector, session, connector.AccessControl!.BuildPrivilegesCommand(user, "user"));
            Assert.NotEmpty(grants);
        }

        await AccessScenario.ApplyAsync(connector, session, new AccessChange(AccessChangeKind.DropPrincipal, user, "user"));
        Assert.False(await AccessScenario.HasPrincipalAsync(connector, session, user));
    }
}
