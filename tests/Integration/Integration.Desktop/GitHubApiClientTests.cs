using System.Net;
using System.Text;
using MyDataAdministrator.Application.Contracts.GitHosting;
using MyDataAdministrator.Infrastructure.GitHosting;

namespace MyDataAdministrator.IntegrationTests.Desktop;

/// <summary>The GitHub client against made-up answers (ADR-MDA-105); no real account is involved.</summary>
public sealed class GitHubApiClientTests
{
    private const string Token = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheTokenGoesOnlyInTheHeader_ToTheFixedHost()
    {
        var stub = new Stub(_ => Answer("""{"login":"me"}"""));
        using var client = new GitHubApiClient(stub);

        Assert.Equal("me", (await client.GetLoginAsync(Token.AsMemory(), Ct)).Value);

        var (method, uri, authorization, _) = Assert.Single(stub.Requests);
        Assert.Equal("GET https://api.github.com/user", $"{method} {uri}");
        Assert.Equal("Bearer " + Token, authorization);
    }

    [Fact]
    public async Task List_ReadsEveryPage_AndDropsAddressesOfOtherHosts()
    {
        var full = "[" + string.Join(',', Enumerable.Range(0, GitHubApiClient.PageSize).Select(i => Repository("me/r" + i, "github.com"))) + "]";
        var stub = new Stub(r => Answer(r.RequestUri!.Query.EndsWith("page=1", StringComparison.Ordinal)
            ? full
            : "[" + Repository("me/last", "github.com") + "," + Repository("me/evil", "github.com.evil.example") + "]"));
        using var client = new GitHubApiClient(stub);

        var listed = (await client.ListAsync(Token.AsMemory(), Ct)).Value;

        Assert.Equal(GitHubApiClient.PageSize + 1, listed.Repositories.Count);
        Assert.False(listed.Truncated);
        Assert.DoesNotContain(listed.Repositories, r => r.FullName == "me/evil");
    }

    [Fact]
    public async Task Update_SendsOnlyWhatChanged_Once()
    {
        var stub = new Stub(_ => Answer(Repository("me/app", "github.com")));
        using var client = new GitHubApiClient(stub);

        Assert.True((await client.UpdateAsync(Token.AsMemory(), "me/app", new HostedRepositoryPatch(IsPrivate: false), Ct)).IsSuccess);

        var (method, uri, _, body) = Assert.Single(stub.Requests);
        Assert.Equal("PATCH https://api.github.com/repos/me/app", $"{method} {uri}");
        Assert.Equal("""{"private":false}""", body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "githost.authentication")]
    [InlineData(HttpStatusCode.Forbidden, "githost.forbidden")]
    [InlineData(HttpStatusCode.NotFound, "githost.not_found")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "githost.rejected")]
    [InlineData(HttpStatusCode.TooManyRequests, "githost.rate_limited")]
    [InlineData(HttpStatusCode.MovedPermanently, "githost.server_error")]
    public async Task AFailure_NeverRepeatsWhatTheServerWrote(HttpStatusCode status, string code)
    {
        var stub = new Stub(_ => Answer("""{"message":"server text ghp_leak"}""", status));
        using var client = new GitHubApiClient(stub);

        var result = await client.DeleteAsync(Token.AsMemory(), "me/app", Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.DoesNotContain("server text", result.Error.Message, StringComparison.Ordinal);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Delete_WithNoContent_Succeeds()
    {
        using var client = new GitHubApiClient(new Stub(_ => new HttpResponseMessage(HttpStatusCode.NoContent)));

        Assert.True((await client.DeleteAsync(Token.AsMemory(), "me/app", Ct)).IsSuccess);
    }

    [Fact]
    public async Task AChangeWithoutAnAnswer_IsUnknown_AndNeverSentAgain()
    {
        Func<HttpRequestMessage, HttpResponseMessage>[] answers =
        [
            _ => throw new TaskCanceledException(),
            _ => throw new HttpRequestException(HttpRequestError.ResponseEnded),
            _ => Answer("{}", HttpStatusCode.BadGateway),
            _ => Answer("not json"),
        ];
        foreach (var answer in answers)
        {
            var stub = new Stub(answer);
            using var client = new GitHubApiClient(stub);

            var result = await client.CreateAsync(Token.AsMemory(), null, "app", "", true, Ct);

            Assert.Equal("githost.result_unknown", result.Error!.Code);
            Assert.Single(stub.Requests);
        }
    }

    [Fact]
    public async Task AChangeThatNeverLeft_AndAReading_AreNotUnknown()
    {
        using var offline = new GitHubApiClient(new Stub(_ => throw new HttpRequestException(HttpRequestError.NameResolutionError)));
        Assert.Equal("githost.unreachable", (await offline.DeleteAsync(Token.AsMemory(), "me/app", Ct)).Error!.Code);

        using var slow = new GitHubApiClient(new Stub(_ => throw new TaskCanceledException()));
        Assert.Equal("githost.timeout", (await slow.GetLoginAsync(Token.AsMemory(), Ct)).Error!.Code);
    }

    [Fact]
    public void TheHandler_DoesNotFollowRedirects()
    {
        using var handler = GitHubApiClient.CreateHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
    }

    private static string Repository(string fullName, string host) =>
        $$$"""{"full_name":"{{{fullName}}}","name":"x","clone_url":"https://{{{host}}}/{{{fullName}}}.git","private":true,"default_branch":"main","permissions":{"admin":true}}""";

    private static HttpResponseMessage Answer(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(string Method, string Uri, string Authorization, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization!.ToString(), body));
            return answer(request);
        }
    }
}
