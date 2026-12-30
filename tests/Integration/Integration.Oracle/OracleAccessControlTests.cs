using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Security;
using MyDataAdministrator.TestSupport;
using Oracle.ManagedDataAccess.Client;

namespace MyDataAdministrator.IntegrationTests.Oracle;

/// <summary>Users and roles with an account that manages them; <c>MDA_TEST_ORACLE</c> is that of SYSTEM in oracle.yml.</summary>
public sealed class OracleAccessControlTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UsersAndRoles_AreCreatedReadAndDropped()
    {
        var text = Environment.GetEnvironmentVariable("MDA_TEST_ORACLE");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(text), "MDA_TEST_ORACLE is not set: no Oracle server.");
        var admin = new OracleConnectionStringBuilder(text);
        var parts = admin.DataSource.Split('/');
        var connector = new OracleConnector(TimeProvider.System);
        using var secret = new SecretLease(admin.Password.ToCharArray());
        var opened = await connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(parts[0], parts[1], admin.UserID, secret, false, false, TimeSpan.FromSeconds(30), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        await using var session = opened.Value;

        await AccessRoundTrip.RunAsync(connector, session, Ct);
    }
}
