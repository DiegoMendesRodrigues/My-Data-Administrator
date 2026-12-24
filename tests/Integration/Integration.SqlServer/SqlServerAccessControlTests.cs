using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.SqlServer;

namespace MyDataAdministrator.IntegrationTests.SqlServer;

/// <summary>Logins, users, roles and grants against a real server (ADR-MDA-069), including what the ADR left to confirm.</summary>
public sealed class SqlServerAccessControlTests : IAsyncLifetime
{
    private const string Password = "Se'nha\\ Forte \"1\" !";
    private readonly SqlServerServer _server = new();
    private readonly SqlServerConnector _connector = new(TimeProvider.System);
    private readonly string _name = "mda_ac_" + Guid.NewGuid().ToString("N")[..10];
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IAccessControlProvider Provider => _connector.AccessControl!;

    public async ValueTask InitializeAsync()
    {
        await _server.InitializeAsync();
        _session = (await _connector.ConnectionFactory.OpenAsync(_server.Options(), Ct)).Value;
        await RunAsync("CREATE TABLE dbo.t (id int, secret int)");
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            // Logins and server roles live in the whole instance.
            await RunAsync($"IF SUSER_ID(N'{_name}') IS NOT NULL DROP LOGIN [{_name}]");
            await RunAsync($"IF SUSER_ID(N'{_name}_sr') IS NOT NULL DROP SERVER ROLE [{_name}_sr]");
            await _session.DisposeAsync();
        }

        await _server.DisposeAsync();
    }

    [Fact]
    public async Task EveryChange_RunsInOneTransaction_AndTheCatalogShowsIt()
    {
        var role = _name + "_r";
        AccessChange[] create =
        [
            new(AccessChangeKind.CreatePrincipal, _name, PrincipalScopes.Login, Options: new(true), Password: new(Password)),
            new(AccessChangeKind.CreatePrincipal, _name, PrincipalScopes.User, Options: new(true)),
            new(AccessChangeKind.CreatePrincipal, role, PrincipalScopes.DatabaseRole, Options: new(false)),
            new(AccessChangeKind.CreatePrincipal, _name + "_sr", PrincipalScopes.ServerRole, Options: new(false)),
            new(AccessChangeKind.GrantRole, _name, PrincipalScopes.User, Role: role),
            new(AccessChangeKind.GrantRole, _name, PrincipalScopes.Login, Role: _name + "_sr"),
            new(AccessChangeKind.GrantPrivilege, role, PrincipalScopes.DatabaseRole, ObjectType: "table", Schema: "dbo", Object: "t", Privilege: "SELECT"),
            new(AccessChangeKind.GrantPrivilege, _name, PrincipalScopes.User, ObjectType: "schema", Object: "dbo", Privilege: "INSERT", WithOption: true),
            new(AccessChangeKind.GrantPrivilege, _name, PrincipalScopes.User, ObjectType: "database", Object: "x", Privilege: "CREATE VIEW"),
            new(AccessChangeKind.SetPassword, _name, PrincipalScopes.Login, Password: new(Password + "2")),
            new(AccessChangeKind.AlterPrincipal, _name, PrincipalScopes.Login, Options: new(true)),
        ];

        // Rolled back first: nothing stays, so every command takes part in the transaction.
        Assert.True((await _session!.BeginTransactionAsync(new TransactionOptions(null, false), Ct)).IsSuccess);
        await ApplyAsync(create);
        Assert.True((await _session.RollbackAsync(Ct)).IsSuccess);
        Assert.DoesNotContain(await RowsAsync(Provider.BuildPrincipalsCommand()), r => ((string)r["name"]!).StartsWith(_name, StringComparison.Ordinal));

        await ApplyAsync(create);
        var principals = await RowsAsync(Provider.BuildPrincipalsCommand());
        Assert.Equal(["database_role", "login", "server_role", "user"],
            principals.Where(r => ((string)r["name"]!).StartsWith(_name, StringComparison.Ordinal)).Select(r => (string)r["scope"]!).Order(StringComparer.Ordinal));
        var memberships = await RowsAsync(Provider.BuildMembershipsCommand());
        Assert.Contains(memberships, r => (string)r["role_name"]! == role && (string)r["member_name"]! == _name);

        var grants = (await RowsAsync(Provider.BuildPrivilegesCommand(_name, PrincipalScopes.User)))
            .Select(r => ((string)r["object_type"]!, (string)r["privilege"]!, (string)r["grantee"]!)).ToList();
        Assert.Contains(("table", "SELECT", role), grants);
        Assert.Contains(("schema", "INSERT", _name), grants);
        Assert.Contains(("database", "CREATE VIEW", _name), grants);
        await RowsAsync(Provider.BuildPrivilegesCommand(_name, PrincipalScopes.Login));

        await ApplyAsync(
        [
            new(AccessChangeKind.RevokePrivilege, role, PrincipalScopes.DatabaseRole, ObjectType: "table", Schema: "dbo", Object: "t", Privilege: "SELECT"),
            new(AccessChangeKind.RevokeRole, _name, PrincipalScopes.User, Role: role),
            new(AccessChangeKind.RevokeRole, _name, PrincipalScopes.Login, Role: _name + "_sr"),
            new(AccessChangeKind.DropPrincipal, role, PrincipalScopes.DatabaseRole),
            new(AccessChangeKind.DropPrincipal, _name, PrincipalScopes.User),
            new(AccessChangeKind.DropPrincipal, _name, PrincipalScopes.Login),
            new(AccessChangeKind.DropPrincipal, _name + "_sr", PrincipalScopes.ServerRole),
        ]);
    }

    private async Task ApplyAsync(IReadOnlyList<AccessChange> changes)
    {
        foreach (var step in Provider.BuildScript(changes, null).Value)
        {
            await RunAsync(step.Text);
        }
    }

    private async Task RunAsync(string text)
    {
        var run = await _connector.QueryExecutor.ExecuteAsync(
            _session!, new DatabaseCommand(text, new Dictionary<string, object?>(), 30, false), null, Ct);
        Assert.True(run.IsSuccess, run.Error?.Message);
    }

    private async Task<List<Dictionary<string, object?>>> RowsAsync(DatabaseCommand command)
    {
        var run = await _connector.QueryExecutor.ExecuteAsync(_session!, command, null, Ct);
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
