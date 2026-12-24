using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.PostgreSql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>The catalog reads of users, roles and grants against a real server (ADR-MDA-069).</summary>
public sealed class PostgreSqlAccessControlTests : IAsyncLifetime
{
    private readonly PostgreSqlServer _server = new();
    private readonly PostgreSqlConnector _connector = new(TimeProvider.System);
    private readonly string _user = "mda_u_" + Guid.NewGuid().ToString("N")[..10];
    private readonly string _role = "mda_r_" + Guid.NewGuid().ToString("N")[..10];
    private bool _seeded;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _server.InitializeAsync();
        await _server.SeedAsync($"""
            CREATE ROLE {_role};
            CREATE ROLE {_user} LOGIN IN ROLE {_role};
            CREATE TABLE public.t (id int, secret text);
            GRANT SELECT ON public.t TO {_role};
            GRANT INSERT ON public.t TO {_user} WITH GRANT OPTION;
            GRANT UPDATE (secret) ON public.t TO {_user};
            """);
        _seeded = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_seeded)
        {
            // The roles live in the whole cluster: they go before the database.
            await _server.SeedAsync($"DROP OWNED BY {_user}, {_role}; DROP ROLE {_user}, {_role};");
        }

        await _server.DisposeAsync();
    }

    [Fact]
    public async Task Catalog_GivesPrincipalsMembershipsAndGrantsWithTheirOrigin()
    {
        var provider = _connector.AccessControl!;
        await using var session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(readOnly: true), Ct)).Value;

        var principals = await RowsAsync(session, provider.BuildPrincipalsCommand());
        var user = Assert.Single(principals, r => (string)r["name"]! == _user);
        Assert.Equal(1, Convert.ToInt32(user["can_login"], null));

        var memberships = await RowsAsync(session, provider.BuildMembershipsCommand());
        Assert.Contains(memberships, r => (string)r["role_name"]! == _role && (string)r["member_name"]! == _user);

        var grants = await RowsAsync(session, provider.BuildPrivilegesCommand(_user, null));
        var found = grants.Select(r => ((string)r["object_type"]!, (string)r["object_name"]!, (string)r["privilege"]!, (string)r["grantee"]!)).ToList();
        Assert.Contains(("table", "t", "SELECT", _role), found);
        Assert.Contains(("table", "t", "INSERT", _user), found);
        Assert.Contains(("column", "t.secret", "UPDATE", _user), found);
    }

    [Fact]
    public async Task Changes_AreAcceptedByTheServer_AndTheVerifierLetsTheUserIn()
    {
        var provider = _connector.AccessControl!;
        var created = _user + "_n";
        const string Password = "Se'nha\\ com \"aspas\" 1";
        var script = provider.BuildScript(
        [
            new(AccessChangeKind.CreatePrincipal, created, Options: new(true, ValidUntil: "2099-01-01"), Password: new(Password)),
            new(AccessChangeKind.GrantRole, created, Role: _role),
            new(AccessChangeKind.GrantPrivilege, created, ObjectType: "table", Schema: "public", Object: "t", Privilege: "DELETE"),
            new(AccessChangeKind.GrantPrivilege, created, ObjectType: "schema", Object: "public", Privilege: "USAGE", WithOption: true),
        ], null).Value;
        await using var session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(), Ct)).Value;
        foreach (var step in script)
        {
            await RunAsync(session, step.Text);
        }

        try
        {
            var options = _server.Options(password: Password) with { UserName = created };
            var opened = await _connector.ConnectionFactory.TestAsync(options, Ct);
            Assert.True(opened.IsSuccess, opened.Error?.Message);
        }
        finally
        {
            var undo = provider.BuildScript(
            [
                new(AccessChangeKind.RevokePrivilege, created, ObjectType: "table", Schema: "public", Object: "t", Privilege: "DELETE"),
                new(AccessChangeKind.RevokePrivilege, created, ObjectType: "schema", Object: "public", Privilege: "USAGE"),
                new(AccessChangeKind.RevokeRole, created, Role: _role),
                new(AccessChangeKind.DropPrincipal, created),
            ], null).Value;
            foreach (var step in undo)
            {
                await RunAsync(session, step.Text);
            }
        }
    }

    private async Task RunAsync(IDatabaseSession session, string text)
    {
        var run = await _connector.QueryExecutor.ExecuteAsync(
            session, new DatabaseCommand(text, new Dictionary<string, object?>(), 30, false), null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
    }

    private async Task<List<Dictionary<string, object?>>> RowsAsync(IDatabaseSession session, DatabaseCommand command)
    {
        var run = await _connector.QueryExecutor.ExecuteAsync(session, command, null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
        var set = run.Value.ResultSets[0];
        var rows = new List<Dictionary<string, object?>>();
        await foreach (var row in set.Rows.WithCancellation(Ct))
        {
            rows.Add(set.Columns.Select((c, i) => (c.Name, row[i])).ToDictionary(c => c.Name, c => c.Item2, StringComparer.Ordinal));
        }

        return rows;
    }
}
