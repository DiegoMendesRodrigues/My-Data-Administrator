using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Infrastructure.Cloud.Aws;
using MyDataAdministrator.Infrastructure.Cloud.Azure;
using MyDataAdministrator.Infrastructure.Cloud.Google;

namespace MyDataAdministrator.UnitTests.Infrastructure;

/// <summary>The parts of the cloud adapters that need no cloud account (ADR-MDA-031); the real sign-in is in the manual acceptance.</summary>
public sealed class CloudIdentityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("mydb.cluster-abc123.sa-east-1.rds.amazonaws.com", "sa-east-1")]
    [InlineData("mydb.proxy-abc123.us-east-2.rds.amazonaws.com", "us-east-2")]
    [InlineData("abcdefg.dsql.us-east-1.on.aws", "us-east-1")]
    [InlineData("localhost", null)]
    [InlineData("db.example.com", null)]
    public void RegionFromHost_ReadsTheRegionOfAwsHostNames(string host, string? region) =>
        Assert.Equal(region, AwsTokenProvider.RegionFromHost(host));

    [Fact]
    public async Task Aws_WithoutAUser_ForRds_AsksForIt()
    {
        var request = new AccessTokenRequest(AccessTokenKinds.AwsIam, "rds", "x.y.sa-east-1.rds.amazonaws.com", 5432, null, new Dictionary<string, string> { ["aws_profile"] = "perfil-que-nao-existe" });

        var result = await new AwsTokenProvider().AcquireAsync(request, Ct);

        // Without a credential the answer is the fixed, actionable message; it never carries the SDK text.
        Assert.True(result.IsFailure);
        Assert.Contains(result.Error!.Code, new[] { "aws.credentials_missing", "aws.user_required" });
    }

    [Fact]
    public void EachAdapter_ServesItsOwnKind()
    {
        Assert.Equal(AccessTokenKinds.AwsIam, new AwsTokenProvider().Kind);
        Assert.Equal(AccessTokenKinds.AzureEntra, new AzureTokenProvider().Kind);
        Assert.Equal(AccessTokenKinds.GoogleIam, new GoogleTokenProvider().Kind);
    }

    [Fact]
    public void Scopes_AreTheOnesOfTheDatabaseServices()
    {
        Assert.Equal("https://database.windows.net/.default", AzureTokenProvider.Scope);
        Assert.Equal("https://www.googleapis.com/auth/sqlservice.login", GoogleTokenProvider.Scope);
    }
}
