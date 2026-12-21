using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Engines.Connectivity;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectivity;

public sealed class CredentialSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private readonly StubSecretStore _secrets = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConnectionProfile Profile(
        string connector, AuthenticationKind authentication, string endpoint, string? user = "app",
        SecretReference? secret = null, IReadOnlyDictionary<string, string>? options = null) =>
        ConnectionProfile.Create(
            "Nuvem", new ConnectorId(connector), EnvironmentKind.Production, authentication, endpoint, null, user,
            secret, readOnly: false, requireTls: true, 15, Now, providerOptions: options).Value;

    [Fact]
    public async Task Password_ComesFromTheSecretStore()
    {
        var source = new CredentialSource(_secrets, []);

        var lease = (await source.AcquireAsync(Profile("aurora-postgresql", AuthenticationKind.UsernamePassword, "db", secret: new SecretReference("stub", "k")), Ct)).Value;

        Assert.Equal("s3cr3t", new string(lease!.Value.Span));
    }

    [Fact]
    public async Task NoSecret_MeansNoLease()
    {
        var source = new CredentialSource(_secrets, []);

        Assert.Null((await source.AcquireAsync(Profile("aurora-postgresql", AuthenticationKind.None, "db"), Ct)).Value);
    }

    [Fact]
    public async Task CloudIdentity_AsksTheProviderOfTheConnector_WithHostPortUserAndOptions()
    {
        var provider = new FakeTokenProvider(AccessTokenKinds.AwsIam);
        var source = new CredentialSource(_secrets, [provider]);
        var profile = Profile(
            "aurora-postgresql", AuthenticationKind.ExternalIdentity, "mydb.cluster-x.sa-east-1.rds.amazonaws.com:5433",
            options: new Dictionary<string, string> { ["region"] = "sa-east-1" });

        var lease = (await source.AcquireAsync(profile, Ct)).Value;

        var request = Assert.Single(provider.Requests);
        Assert.Equal(("rds", "mydb.cluster-x.sa-east-1.rds.amazonaws.com", 5433, "app"), (request.Service, request.Host, request.Port, request.UserName));
        Assert.Equal("sa-east-1", request.Options["region"]);
        Assert.Equal("token-1", new string(lease!.Value.Span));
        Assert.Empty(_secrets.Leases);
    }

    [Theory]
    [InlineData("aurora-dsql", "dsql", AccessTokenKinds.AwsIam)]
    [InlineData("alloydb", "cloudsql", AccessTokenKinds.GoogleIam)]
    [InlineData("azure-sql", "sql", AccessTokenKinds.AzureEntra)]
    public async Task EachCloudConnector_UsesItsOwnProviderAndService(string connector, string service, string kind)
    {
        var providers = new[] { AccessTokenKinds.AwsIam, AccessTokenKinds.GoogleIam, AccessTokenKinds.AzureEntra }.Select(k => new FakeTokenProvider(k)).ToArray();
        var source = new CredentialSource(_secrets, providers);

        await source.AcquireAsync(Profile(connector, AuthenticationKind.ExternalIdentity, "host"), Ct);

        var used = Assert.Single(providers, p => p.Requests.Count == 1);
        Assert.Equal(kind, used.Kind);
        Assert.Equal(service, used.Requests[0].Service);
    }

    [Fact]
    public async Task CloudIdentity_WithoutAnAdapter_IsADependencyError()
    {
        var source = new CredentialSource(_secrets, []);

        var result = await source.AcquireAsync(Profile("azure-sql", AuthenticationKind.ExternalIdentity, "host"), Ct);

        Assert.Equal(ErrorCategory.Dependency, result.Error!.Category);
    }

    [Fact]
    public async Task CloudIdentity_OnAConnectorWithoutOne_IsUnsupported()
    {
        var source = new CredentialSource(_secrets, [new FakeTokenProvider(AccessTokenKinds.AwsIam)]);

        var result = await source.AcquireAsync(Profile("postgresql", AuthenticationKind.ExternalIdentity, "host"), Ct);

        Assert.Equal("connection.identity_unsupported", result.Error!.Code);
    }

    [Theory]
    [InlineData("host", 5432, "host", true)]
    [InlineData("host:1433", 5432, "host", true)]
    [InlineData("host:0", 5432, "", false)]
    [InlineData("  ", 5432, "", false)]
    [InlineData("::1", 5432, "::1", true)]
    public void TrySplit_ReadsHostAndPort(string endpoint, int defaultPort, string host, bool ok)
    {
        Assert.Equal(ok, CredentialSource.TrySplit(endpoint, defaultPort, out var h, out var p));
        Assert.Equal(host, h);
        if (ok)
        {
            Assert.Equal(endpoint.Contains("host:1433", StringComparison.Ordinal) ? 1433 : defaultPort, p);
        }
    }

    private sealed class FakeTokenProvider(string kind) : IAccessTokenProvider
    {
        public List<AccessTokenRequest> Requests { get; } = [];

        public string Kind { get; } = kind;

        public Task<Result<SecretLease>> AcquireAsync(AccessTokenRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult<Result<SecretLease>>(new SecretLease("token-1".ToCharArray()));
        }
    }
}
