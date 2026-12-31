using System.Net;
using MyDataAdministrator.Infrastructure.GitHosting;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The current version published by the website (ADR-MDA-007): anonymous, one fixed address, only the version.</summary>
public sealed class ReleaseFeedClientTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadsOnlyTheVersion_WithoutCredentials()
    {
        var handler = new Fixed(HttpStatusCode.OK, """{"version":"9.8.7","websiteLink":"https://elsewhere.example"}""");
        using var client = new ReleaseFeedClient(handler);

        var version = await client.GetLatestVersionAsync(Cancel);

        Assert.Equal("9.8.7", version.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://mydataadministrator.aplicativoia.online/version.php", request.RequestUri!.ToString());
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, "")]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"version":9}""")]
    [InlineData(HttpStatusCode.OK, """{"version":""}""")]
    [InlineData(HttpStatusCode.OK, """{"version":"visit <a> now"}""")]
    public async Task AnythingElse_IsAFailure(HttpStatusCode status, string body)
    {
        using var client = new ReleaseFeedClient(new Fixed(status, body));

        Assert.True((await client.GetLatestVersionAsync(Cancel)).IsFailure);
    }

    private sealed class Fixed(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
