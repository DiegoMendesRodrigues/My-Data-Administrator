using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MySql;
using MyDataAdministrator.Security;
using MySqlConnector;

namespace MyDataAdministrator.IntegrationTests.MySql;

/// <summary>Connection-string rules of ADR-MDA-012; no server needed.</summary>
public sealed class ConnectionStringTests
{
    private static readonly MySqlFamilyConnectionFactory Factory = new(new MySqlFamilyProvider("mysql", "MySQL"), TimeProvider.System);

    private static ConnectionOptions Options(string endpoint, bool tls = false, string? database = null, SecretLease? secret = null) =>
        new(endpoint, database, "app", secret, false, tls, TimeSpan.FromSeconds(8), new Dictionary<string, string>());

    [Fact]
    public void Defaults_NoPoolPreferredTlsAndUserVariables()
    {
        var builder = Factory.BuildConnectionString(Options("db.local")).Value;

        Assert.Equal(("db.local", 3306u), (builder.Server, builder.Port));
        Assert.Equal(string.Empty, builder.Database);
        Assert.False(builder.Pooling);
        Assert.Equal(MySqlSslMode.Preferred, builder.SslMode);
        Assert.False(builder.AllowPublicKeyRetrieval);
        Assert.True(builder.AllowUserVariables);
        Assert.True(builder.AllowZeroDateTime);
        Assert.Equal(8u, builder.ConnectionTimeout);
        Assert.Equal("My Data Administrator", builder.ApplicationName);
    }

    [Fact]
    public void TlsSecretAndDatabase_AreApplied()
    {
        using var lease = new SecretLease("pw".ToCharArray());

        var builder = Factory.BuildConnectionString(Options("db.local:3307", tls: true, database: "shop", secret: lease)).Value;

        Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
        Assert.Equal((3307u, "shop", "app", "pw"), (builder.Port, builder.Database, builder.UserID, builder.Password));
    }

    [Theory]
    [InlineData("", "mysql.endpoint_required")]
    [InlineData(@"srv\inst", "mysql.invalid_endpoint")]
    [InlineData("host;SslMode=None", "mysql.invalid_endpoint")]
    public void InvalidEndpoint_IsRejected(string endpoint, string code) =>
        Assert.Equal(code, Factory.BuildConnectionString(Options(endpoint)).Error!.Code);

    [Fact]
    public void BothConnectorsAreDistinctAndUsePasswords()
    {
        var mysql = new MySqlServerConnector(TimeProvider.System).Descriptor;
        var mariadb = new MariaDbConnector(TimeProvider.System).Descriptor;

        Assert.Equal(("mysql", "MySQL"), (mysql.Id, mysql.DisplayName));
        Assert.Equal(("mariadb", "MariaDB"), (mariadb.Id, mariadb.DisplayName));
        Assert.Equal(["UsernamePassword"], mariadb.SupportedAuthenticationKinds);
    }
}
