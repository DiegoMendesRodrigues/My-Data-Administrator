using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Oracle;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.IntegrationTests.Oracle;

/// <summary>Connection-string and provider rules of ADR-MDA-032; no server needed.</summary>
public sealed class OracleConnectionTests
{
    private static readonly OracleProvider Provider = new("oracle", "Oracle");
    private static readonly OracleConnectionFactory Factory = new(Provider, TimeProvider.System);

    private static ConnectionOptions Options(string endpoint, string? service = "FREEPDB1", bool tls = false, SecretLease? secret = null) =>
        new(endpoint, service, "app", secret, false, tls, TimeSpan.FromSeconds(8), new Dictionary<string, string>());

    [Fact]
    public void Defaults_UseTheEasyConnectStringWithoutPooling()
    {
        using var lease = new SecretLease("pw".ToCharArray());

        var builder = Factory.BuildConnectionString(Options("db.local", secret: lease)).Value;

        Assert.Equal("db.local:1521/FREEPDB1", builder.DataSource);
        Assert.False(builder.Pooling);
        Assert.Equal((8, "app", "pw"), (builder.ConnectionTimeout, builder.UserID, builder.Password));
    }

    [Fact]
    public void TlsAndPort_AreApplied() =>
        Assert.Equal("tcps://db.local:2484/SVC", Factory.BuildConnectionString(Options("db.local:2484", "SVC", tls: true)).Value.DataSource);

    [Fact]
    public void Ipv6Hosts_AreBracketed() =>
        Assert.Equal("[::1]:1521/SVC", Factory.BuildConnectionString(Options("[::1]", "SVC")).Value.DataSource);

    [Theory]
    [InlineData("", "FREEPDB1", "oracle.endpoint_required")]
    [InlineData("host;x=1", "FREEPDB1", "oracle.invalid_endpoint")]
    [InlineData("db.local", null, "oracle.service_required")]
    [InlineData("db.local", "  ", "oracle.service_required")]
    [InlineData("db.local", "svc)(HOST=evil", "oracle.service_invalid")]
    [InlineData("db.local", "a b", "oracle.service_invalid")]
    public void InvalidInput_IsRejected(string endpoint, string? service, string code) =>
        Assert.Equal(code, Factory.BuildConnectionString(Options(endpoint, service)).Error!.Code);

    [Theory]
    [InlineData("SELECT 1 FROM dual;", "SELECT 1 FROM dual")]
    [InlineData("SELECT 1 FROM dual ;  ", "SELECT 1 FROM dual")]
    [InlineData("BEGIN NULL; END;", "BEGIN NULL; END;")]
    [InlineData("BEGIN NULL; END;\n/", "BEGIN NULL; END;")]
    [InlineData("create or replace procedure p as begin null; end;\n/", "create or replace procedure p as begin null; end;")]
    [InlineData("DECLARE x NUMBER; BEGIN x := 1; END;", "DECLARE x NUMBER; BEGIN x := 1; END;")]
    public void TrailingSemicolon_GoesOnlyFromPlainStatements(string text, string expected) =>
        Assert.Equal(expected, Provider.PrepareCommandText(text));

    [Fact]
    public void Parameters_AreBoundWithoutTheColon()
    {
        Assert.Equal("p0", Provider.ParameterName(":p0"));
        Assert.Equal("p0", Provider.ParameterName("p0"));
        Assert.Equal(1, Provider.NormalizeParameter(true));
        Assert.Equal(16, Assert.IsType<byte[]>(Provider.NormalizeParameter(Guid.NewGuid())).Length);
    }

    [Fact]
    public void Manifest_ReadOnlyContext_ExplainsTheGuard()
    {
        var connector = new OracleConnector(TimeProvider.System);
        var manifest = connector.GetManifest(new ConnectionContext(ConnectionId.New(), new ConnectorId("oracle"), EnvironmentKind.Development, true, null));

        var query = manifest.Capabilities.Single(c => c.Key == CapabilityKeys.QueryExecute);
        Assert.Equal(CapabilityState.ReadOnly, query.State);
        Assert.Contains("READ ONLY", query.Explanation, StringComparison.Ordinal);
    }
}
