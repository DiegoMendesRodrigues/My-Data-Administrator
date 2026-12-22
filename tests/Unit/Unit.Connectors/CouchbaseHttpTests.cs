using System.Net;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Couchbase;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The query service reports most failures in the body, with its own codes (ADR-MDA-036).</summary>
public sealed class CouchbaseHttpTests
{
    [Theory]
    [InlineData(1080, HttpStatusCode.OK, ErrorCategory.Timeout)]
    [InlineData(1080, HttpStatusCode.InternalServerError, ErrorCategory.Timeout)]
    [InlineData(3000, HttpStatusCode.OK, ErrorCategory.Syntax)]
    public async Task ErrorsInTheBody_AreMappedByTheirCode(int code, HttpStatusCode status, ErrorCategory expected)
    {
        using var client = new HttpClient(new StubHandler(status, $$"""{"errors":[{"code":{{code}},"msg":"x"}],"status":"timeout"}"""))
        {
            BaseAddress = new Uri("http://localhost:8093/"),
        };

        var result = await CouchbaseHttp.QueryAsync(client, "SELECT 1", new Dictionary<string, object?>(), 1, TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Error!.Category);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
