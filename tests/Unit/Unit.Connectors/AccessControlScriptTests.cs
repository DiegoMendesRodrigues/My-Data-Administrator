using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Connectors.Relational.Access;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Users and roles of Oracle, Firebird, Azure SQL Database and SingleStore (ADR-MDA-095).</summary>
public sealed class AccessControlScriptTests
{
    private const string Secret = "s3cr'et";

    private static AccessChange Create(string name, string? scope, bool login = true, string? password = Secret) => new(
        AccessChangeKind.CreatePrincipal, name, scope, Options: new PrincipalOptions(login), Password: password is null ? null : new NewPassword(password));

    private static IReadOnlyList<AccessStep> Script(IAccessControlProvider provider, params AccessChange[] changes) =>
        provider.BuildScript(changes, null).Value!;

    [Fact]
    public void Oracle_WritesNewNamesInCapitals_AndNeverShowsThePassword()
    {
        var steps = Script(
            new OracleAccessControl(), Create("maria", PrincipalScopes.User),
            new AccessChange(AccessChangeKind.GrantPrivilege, "maria", PrincipalScopes.User, ObjectType: "database", Object: "x", Privilege: "CREATE TABLE"));

        Assert.Equal(["CREATE USER \"MARIA\" IDENTIFIED BY \"s3cr'et\"", "GRANT CREATE SESSION TO \"MARIA\"", "GRANT CREATE TABLE TO \"MARIA\""], steps.Select(s => s.Text));
        Assert.DoesNotContain(steps, s => s.Masked.Contains(Secret, StringComparison.Ordinal));
        Assert.All(steps, s => Assert.False(s.Transactional));
        Assert.True(new OracleAccessControl().BuildScript([Create("x", PrincipalScopes.User, password: "a\"b")], null).IsFailure);
        Assert.True(new OracleAccessControl().BuildScript([new AccessChange(AccessChangeKind.DropPrincipal, "SYSTEM", PrincipalScopes.User)], null).IsFailure);
    }

    [Fact]
    public void Firebird_QuotesThePasswordAsText_AndRefusesAnIrregularName()
    {
        var provider = new FirebirdAccessControl();
        var steps = Script(provider, Create("maria", PrincipalScopes.User, login: false), Create("leitura", PrincipalScopes.DatabaseRole, false, null));

        Assert.Equal("CREATE USER \"MARIA\" PASSWORD 's3cr''et' INACTIVE", steps[0].Text);
        Assert.Equal("CREATE USER \"MARIA\" PASSWORD '********' INACTIVE", steps[0].Masked);
        Assert.Equal("CREATE ROLE \"LEITURA\"", steps[1].Text);
        Assert.True(provider.BuildScript([Create("maria silva", PrincipalScopes.User)], null).IsFailure);
    }

    [Fact]
    public void AzureSqlDatabase_HasOnlyContainedUsers()
    {
        var provider = new SqlServerAccessControl(contained: true);

        var step = Assert.Single(Script(provider, Create("maria", PrincipalScopes.User)));

        Assert.Equal("CREATE USER [maria] WITH PASSWORD = N's3cr''et'", step.Text);
        Assert.DoesNotContain("s3cr", step.Masked, StringComparison.Ordinal);
        Assert.True(provider.BuildScript([Create("maria", PrincipalScopes.Login)], null).IsFailure);
        Assert.Equal([PrincipalScopes.User, PrincipalScopes.DatabaseRole], provider.Features.Scopes);
    }

    [Fact]
    public void SingleStore_HasItsOwnProvider_WithoutRoles()
    {
        var provider = new SingleStoreConnector(TimeProvider.System).AccessControl;

        Assert.IsType<SingleStoreAccessControl>(provider);
        var step = Assert.Single(Script(provider, Create("maria@%", null)));
        Assert.Equal("CREATE USER 'maria'@'%' IDENTIFIED BY '********'", step.Masked);
        Assert.True(provider.BuildScript([new AccessChange(AccessChangeKind.GrantRole, "maria@%", null, Role: "r")], null).IsFailure);
    }
}
