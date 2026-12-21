using Microsoft.Data.SqlClient;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.SqlServer;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.SqlServer;

/// <summary>Connection-string rules of ADR-MDA-011; no server needed.</summary>
public sealed class ConnectionStringTests
{
    private static readonly SqlServerConnectionFactory Factory = new(new SqlServerProvider("sqlserver", "SQL Server"), TimeProvider.System);

    private static ConnectionOptions Options(string endpoint, SecretLease? secret = null, bool readOnly = false, bool tls = false) =>
        new(endpoint, null, "app", secret, readOnly, tls, TimeSpan.FromSeconds(9), new Dictionary<string, string>());

    [Fact]
    public void WithoutSecret_UsesIntegratedSecurityAndEncryption()
    {
        var builder = Factory.BuildConnectionString(Options(@"srv\SQLEXPRESS")).Value;

        Assert.Equal(@"srv\SQLEXPRESS", builder.DataSource);
        Assert.Equal("master", builder.InitialCatalog);
        Assert.True(builder.IntegratedSecurity);
        Assert.False(builder.Pooling);
        Assert.Equal(SqlConnectionEncryptOption.Mandatory, builder.Encrypt);
        Assert.True(builder.TrustServerCertificate);
        Assert.Equal(9, builder.ConnectTimeout);
        Assert.Equal(ApplicationIntent.ReadWrite, builder.ApplicationIntent);
        Assert.Equal("My Data Administrator", builder.ApplicationName);
    }

    [Fact]
    public void WithSecretAndTls_UsesSqlLoginAndValidatesCertificate()
    {
        using var lease = new SecretLease("pw".ToCharArray());

        var builder = Factory.BuildConnectionString(Options("db.local:14330", lease, readOnly: true, tls: true)).Value;

        Assert.Equal("db.local,14330", builder.DataSource);
        Assert.False(builder.IntegratedSecurity);
        Assert.Equal(("app", "pw"), (builder.UserID, builder.Password));
        Assert.False(builder.TrustServerCertificate);
        Assert.Equal(ApplicationIntent.ReadOnly, builder.ApplicationIntent);
    }

    [Theory]
    [InlineData("", "sqlserver.endpoint_required")]
    [InlineData("host;Encrypt=false", "sqlserver.invalid_endpoint")]
    public void InvalidEndpoint_IsRejected(string endpoint, string code) =>
        Assert.Equal(code, Factory.BuildConnectionString(Options(endpoint)).Error!.Code);

    [Fact]
    public void IsolationLevels_IncludeSnapshotAndDefaultToReadCommitted()
    {
        var provider = new SqlServerProvider("sqlserver", "SQL Server");

        Assert.Equal(System.Data.IsolationLevel.Snapshot, provider.ParseIsolationLevel("snapshot").Value);
        Assert.Equal(System.Data.IsolationLevel.ReadCommitted, provider.ParseIsolationLevel(null).Value);
    }
}
