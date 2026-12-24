using MyDataAdministrator.Application.Abstractions.Connectors;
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

        var grants = await RowsAsync(session, provider.BuildPrivilegesCommand(_user));
        var found = grants.Select(r => ((string)r["object_type"]!, (string)r["object_name"]!, (string)r["privilege"]!, (string)r["grantee"]!)).ToList();
        Assert.Contains(("table", "t", "SELECT", _role), found);
        Assert.Contains(("table", "t", "INSERT", _user), found);
        Assert.Contains(("column", "t.secret", "UPDATE", _user), found);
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
