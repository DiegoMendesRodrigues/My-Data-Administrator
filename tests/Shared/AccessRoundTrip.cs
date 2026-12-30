using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;

namespace MyDataAdministrator.TestSupport;

/// <summary>A user and a role are created, related, read from the catalog and dropped (ADR-MDA-095).</summary>
internal static class AccessRoundTrip
{
    public static async Task RunAsync(IDatabaseConnector connector, IDatabaseSession session, CancellationToken cancellationToken)
    {
        var provider = connector.AccessControl!;
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var (user, role) = ("MDA_U" + suffix, "MDA_R" + suffix);
        var userScope = PrincipalScopes.User;
        var roleScope = PrincipalScopes.DatabaseRole;

        await ApplyAsync(
            new AccessChange(AccessChangeKind.CreatePrincipal, user, userScope, Options: new PrincipalOptions(true), Password: new NewPassword("Mda_pw_12345")),
            new AccessChange(AccessChangeKind.CreatePrincipal, role, roleScope, Options: new PrincipalOptions(false)),
            new AccessChange(AccessChangeKind.GrantRole, user, userScope, Role: role));
        try
        {
            Assert.Contains(await ReadAsync(provider.BuildPrincipalsCommand()), r => Equals(r["name"], user));
            Assert.Contains(await ReadAsync(provider.BuildMembershipsCommand()), r => Equals(r["member_name"], user) && Equals(r["role_name"], role));
            await ReadAsync(provider.BuildPrivilegesCommand(user, userScope));
            await ApplyAsync(
                new AccessChange(AccessChangeKind.AlterPrincipal, user, userScope, Options: new PrincipalOptions(false)),
                new AccessChange(AccessChangeKind.SetPassword, user, userScope, Password: new NewPassword("Mda_pw_67890")),
                new AccessChange(AccessChangeKind.RevokeRole, user, userScope, Role: role));
        }
        finally
        {
            await ApplyAsync(
                new AccessChange(AccessChangeKind.DropPrincipal, user, userScope),
                new AccessChange(AccessChangeKind.DropPrincipal, role, roleScope));
        }

        async Task ApplyAsync(params AccessChange[] changes)
        {
            var script = provider.BuildScript(changes, null);
            Assert.True(script.IsSuccess, script.Error?.Message);
            foreach (var step in script.Value)
            {
                var run = await connector.QueryExecutor.ExecuteAsync(
                    session, new DatabaseCommand(step.Text, new Dictionary<string, object?>(), 60, false), null, cancellationToken);
                Assert.True(run.IsSuccess, step.Masked + " -> " + run.Error?.Message);
            }
        }

        async Task<List<Dictionary<string, object?>>> ReadAsync(DatabaseCommand command)
        {
            var read = await connector.QueryExecutor.ExecuteAsync(session, command, null, cancellationToken);
            Assert.True(read.IsSuccess, read.Error?.Message);
            var result = read.Value.ResultSets[0];
            var rows = new List<Dictionary<string, object?>>();
            await foreach (var row in result.Rows.WithCancellation(cancellationToken))
            {
                rows.Add(result.Columns.Select((c, i) => (c.Name, row[i])).ToDictionary(p => p.Name, p => p.Item2, StringComparer.OrdinalIgnoreCase));
            }

            return rows;
        }
    }
}
