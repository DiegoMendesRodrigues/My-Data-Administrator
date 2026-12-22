using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Engines.Ai;

namespace MyDataAdministrator.UnitTests.Ai;

public sealed class ProviderTests
{
    private static readonly AiEndpoint Local = new(new Uri("http://localhost:11434"), null);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AiChatRequest Request(AiEndpoint endpoint) =>
        new(endpoint, "m", [new AiMessage(AiRoles.System, "rules"), new AiMessage(AiRoles.User, "ask")]);

    private sealed class Sink : IAiTextSink
    {
        public List<string> Pieces { get; } = [];

        public void Append(string text) => Pieces.Add(text);
    }

    [Fact]
    public async Task Ollama_StreamsTheAnswerAndSendsExactlyTheMessages()
    {
        var handler = new FakeHandler("""
            {"message":{"content":"SEL"},"done":false}
            {"message":{"content":"ECT 1"},"done":false}
            {"message":{"content":""},"done":true,"prompt_eval_count":7,"eval_count":2}
            """);
        var sink = new Sink();

        var result = await new OllamaProvider(new HttpClient(handler)).CompleteAsync(Request(Local), sink, Token);

        Assert.Equal("SELECT 1", result.Value.Text);
        Assert.Equal((7, 2), (result.Value.InputTokens, result.Value.OutputTokens));
        Assert.Equal(["SEL", "ECT 1"], sink.Pieces);
        Assert.Equal("http://localhost:11434/api/chat", handler.Request!.RequestUri!.AbsoluteUri);
        using var sent = JsonDocument.Parse(handler.SentBody);
        Assert.Equal(["rules", "ask"], sent.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("content").GetString()));
    }

    [Fact]
    public async Task Ollama_ACutAnswerIsNotAnAnswer()
    {
        var handler = new FakeHandler("""{"message":{"content":"DROP"},"done":false}""");

        var result = await new OllamaProvider(new HttpClient(handler)).CompleteAsync(Request(Local), null, Token);

        Assert.Equal("ai.bad_response", result.Error!.Code);
    }

    [Fact]
    public async Task OpenAi_ReadsServerSentEventsAndSendsTheKey()
    {
        var handler = new FakeHandler("""
            data: {"choices":[{"delta":{"content":"a"}}]}

            data: {"choices":[{"delta":{"content":"b"},"finish_reason":"stop"}]}

            data: [DONE]
            """);
        var endpoint = new AiEndpoint(new Uri("http://localhost:1234/v1"), "test-key");

        var result = await new OpenAiChatProvider(AiProviderKinds.OpenAiLocal, new HttpClient(handler)).CompleteAsync(Request(endpoint), null, Token);

        Assert.Equal("ab", result.Value.Text);
        Assert.Equal("http://localhost:1234/v1/chat/completions", handler.Request!.RequestUri!.AbsoluteUri);
        Assert.Equal("test-key", handler.Request.Headers.Authorization!.Parameter);
        Assert.DoesNotContain("test-key", endpoint.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "ai.authentication")]
    [InlineData(HttpStatusCode.TooManyRequests, "ai.rate_limited")]
    [InlineData(HttpStatusCode.InternalServerError, "ai.server_error")]
    [InlineData(HttpStatusCode.Redirect, "ai.server_error")]
    public async Task Errors_NeverRepeatTheBodyOfTheServer(HttpStatusCode status, string code)
    {
        var handler = new FakeHandler("echo of the secret prompt", status);

        var result = await new OllamaProvider(new HttpClient(handler)).CompleteAsync(Request(Local), null, Token);

        Assert.Equal(code, result.Error!.Code);
        Assert.DoesNotContain("secret prompt", result.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LocalHandler_ReachesThisComputer()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(
            async () =>
            {
                using var client = await listener.AcceptTcpClientAsync(Token);
                await using var stream = client.GetStream();
                _ = await stream.ReadAsync(new byte[4096], Token);
                const string Body = """{"models":[{"name":"llama"}]}""";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {Body.Length}\r\nConnection: close\r\n\r\n{Body}"), Token);
            },
            Token);
        using var http = new HttpClient(AiHttp.CreateLocalHandler());

        var models = await new OllamaProvider(http).ListModelsAsync(new AiEndpoint(new Uri($"http://127.0.0.1:{port}"), null), Token);
        await server;

        Assert.Equal(["llama"], models.Value);
    }

    [Fact]
    public async Task LocalHandler_RefusesAnAddressOfTheNetwork()
    {
        using var http = new HttpClient(AiHttp.CreateLocalHandler());

        var result = await new OllamaProvider(http).ListModelsAsync(new AiEndpoint(new Uri("http://192.0.2.10:11434"), null), Token);

        Assert.Equal(ErrorCategory.Network, result.Error!.Category);
    }
}
