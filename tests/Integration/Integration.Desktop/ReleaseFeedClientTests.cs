using System.Net;
using MyDataAdministrator.Infrastructure.GitHosting;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The feed of releases (ADR-MDA-007): anonymous, one fixed address, only the tag.</summary>
public sealed class ReleaseFeedClientTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadsOnlyTheTag_WithoutCredentials()
    {
        var handler = new Fixed(HttpStatusCode.OK, """{"tag_name":"v9.8.7","html_url":"https://elsewhere.example"}""");
        using var client = new ReleaseFeedClient(handler);

        var tag = await client.GetLatestTagAsync(Cancel);

        Assert.Equal("v9.8.7", tag.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/repos/DiegoMendesRodrigues/My-Data-Administrator/releases/latest", request.RequestUri!.ToString());
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, "")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "[]")]
    public async Task AnythingElse_IsAFailure(HttpStatusCode status, string body)
    {
        using var client = new ReleaseFeedClient(new Fixed(status, body));

        Assert.True((await client.GetLatestTagAsync(Cancel)).IsFailure);
    }

    [Fact]
    public async Task WithoutAnyRelease_ThereIsNothing()
    {
        using var client = new ReleaseFeedClient(new Fixed(HttpStatusCode.NotFound, "{}"));

        var tag = await client.GetLatestTagAsync(Cancel);

        Assert.True(tag.IsSuccess);
        Assert.Null(tag.Value);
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
