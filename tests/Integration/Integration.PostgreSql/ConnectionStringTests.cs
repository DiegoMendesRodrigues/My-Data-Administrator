using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.PostgreSql;
using MyDataAdministrator.Security;
using Npgsql;

namespace MyDataAdministrator.IntegrationTests.PostgreSql;

/// <summary>Connection-string rules of ADR-MDA-010; no server needed.</summary>
public sealed class ConnectionStringTests
{
    private static readonly PostgreSqlConnectionFactory Factory = new(new PostgreSqlProvider("postgresql", "PostgreSQL"), TimeProvider.System);

    private static ConnectionOptions Options(string endpoint, bool readOnly = false, bool tls = false, string? database = null) =>
        new(endpoint, database, "app", null, readOnly, tls, TimeSpan.FromSeconds(7), new Dictionary<string, string>());

    [Fact]
    public void Defaults_NoPoolPreferTlsAndAppName()
    {
        var builder = Factory.BuildConnectionString(Options("db.local")).Value;

        Assert.Equal("db.local", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("postgres", builder.Database);
        Assert.Equal("app", builder.Username);
        Assert.False(builder.Pooling);
        Assert.Equal(SslMode.Prefer, builder.SslMode);
        Assert.Equal(7, builder.Timeout);
        Assert.Equal("My Data Administrator", builder.ApplicationName);
        Assert.Null(builder.Options);
        Assert.Null(builder.Password);
    }

    [Fact]
    public void RequireTls_VerifiesCertificateAndHost() =>
        Assert.Equal(SslMode.VerifyFull, Factory.BuildConnectionString(Options("db.local", tls: true)).Value.SslMode);

    [Fact]
    public void ReadOnlyProfile_StartsReadOnlyTransactions() =>
        Assert.Equal("-c default_transaction_read_only=on", Factory.BuildConnectionString(Options("db.local:6543", readOnly: true, database: "sales")).Value.Options);

    [Fact]
    public void Secret_BecomesPassword()
    {
        using var lease = new SecretLease("s3cr3t".ToCharArray());

        var builder = Factory.BuildConnectionString(Options("[::1]:5433") with { Secret = lease }).Value;

        Assert.Equal("s3cr3t", builder.Password);
        Assert.Equal("::1", builder.Host);
        Assert.Equal(5433, builder.Port);
    }

    [Theory]
    [InlineData("", "postgresql.endpoint_required")]
    [InlineData("host:99999", "postgresql.invalid_endpoint")]
    [InlineData("host;Password=x", "postgresql.invalid_endpoint")]
    public void InvalidEndpoint_IsRejected(string endpoint, string code) =>
        Assert.Equal(code, Factory.BuildConnectionString(Options(endpoint)).Error!.Code);

    [Fact]
    public void Descriptor_OffersPasswordAndIntegratedAuthentication()
    {
        var connector = new PostgreSqlConnector(TimeProvider.System);

        Assert.Equal(["UsernamePassword", "Integrated"], connector.Descriptor.SupportedAuthenticationKinds);
    }
}
