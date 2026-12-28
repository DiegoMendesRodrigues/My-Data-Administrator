using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.UnitTests.Domain;

public sealed class OdbcDialectTests
{
    // Honouring the option elsewhere would change what the classifier sees as a write (ADR-MDA-090).
    [Theory]
    [InlineData("odbc", "sqlserver-like", "sqlserver-like")]
    [InlineData("sqlserver", "mysql", "sqlserver")]
    public void OnlyTheGenericConnectorTakesTheDialectFromTheProfile(string connector, string chosen, string expected)
    {
        var profile = ConnectionProfile.Create(
            "x", new ConnectorId(connector), EnvironmentKind.Development, AuthenticationKind.None, "DSN=x", null, null, null, false, false,
            5, DateTimeOffset.UnixEpoch, providerOptions: new Dictionary<string, string> { ["sql_dialect"] = chosen });

        Assert.Equal(expected, profile.Value.ToContext().DialectKey);
    }
}
