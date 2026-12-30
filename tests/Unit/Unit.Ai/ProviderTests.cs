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

    private static readonly AiEndpoint Cloud = new(new Uri("https://api.anthropic.com/"), "key-for-test");

    private const string AnthropicStream = """
        event: message_start
        data: {"type":"message_start","message":{"usage":{"input_tokens":11}}}

        data: {"type":"content_block_delta","delta":{"type":"thinking_delta","thinking":"hm"}}

        data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"SELECT 1"}}

        data: {"type":"message_delta","delta":{"stop_reason":"STOP"},"usage":{"output_tokens":3}}

        data: {"type":"message_stop"}
        """;

    [Fact]
    public async Task Anthropic_SendsTheKeyInItsHeaderAndKeepsOnlyTheText()
    {
        var handler = new FakeHandler(AnthropicStream.Replace("STOP", "end_turn", StringComparison.Ordinal));

        var result = await new AnthropicProvider(new HttpClient(handler)).CompleteAsync(Request(Cloud), null, Token);

        Assert.Equal("SELECT 1", result.Value.Text);
        Assert.Equal((11, 3), (result.Value.InputTokens, result.Value.OutputTokens));
        Assert.Equal("https://api.anthropic.com/v1/messages", handler.Request!.RequestUri!.AbsoluteUri);
        Assert.Equal("key-for-test", handler.Request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("2026-10-21", handler.Request.Headers.GetValues("anthropic-version").Single());
        Assert.DoesNotContain("key-for-test", handler.SentBody, StringComparison.Ordinal);
        using var sent = JsonDocument.Parse(handler.SentBody);
        Assert.Equal("rules", sent.RootElement.GetProperty("system").GetString());
        Assert.Equal("user", sent.RootElement.GetProperty("messages").EnumerateArray().Single().GetProperty("role").GetString());
    }

    [Theory]
    [InlineData("refusal", "ai.refused")]
    [InlineData("max_tokens", "ai.bad_response")]
    [InlineData("model_context_window_exceeded", "ai.bad_response")]
    public async Task Anthropic_ARefusalOrACutAnswerIsAnError(string stop, string code)
    {
        var handler = new FakeHandler(AnthropicStream.Replace("STOP", stop, StringComparison.Ordinal));

        var result = await new AnthropicProvider(new HttpClient(handler)).CompleteAsync(Request(Cloud), null, Token);

        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public async Task Anthropic_AnErrorNeverRepeatsTheBodyOrTheKey()
    {
        var handler = new FakeHandler("""{"error":{"message":"bad key-for-test, you sent: ask"}}""", HttpStatusCode.Unauthorized);

        var result = await new AnthropicProvider(new HttpClient(handler)).CompleteAsync(Request(Cloud), null, Token);

        Assert.Equal("ai.authentication", result.Error!.Code);
        Assert.DoesNotContain("key-for-test", result.Error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ask", result.Error.Message, StringComparison.Ordinal);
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
    [InlineData("length")]
    [InlineData("content_filter")]
    [InlineData("model_length")]
    [InlineData("error")]
    [InlineData("insufficient_system_resource")]
    [InlineData("aborted")]
    public async Task OpenAi_ACutAnswerIsNotAnAnswer(string reason)
    {
        var handler = new FakeHandler($$"""
            data: {"choices":[{"delta":{"content":"DROP"},"finish_reason":"{{reason}}"}]}

            data: [DONE]
            """);

        var result = await new OpenAiChatProvider(AiProviderKinds.OpenAi, new HttpClient(handler)).CompleteAsync(Request(Cloud), null, Token);

        Assert.Equal("ai.bad_response", result.Error!.Code);
    }

    [Theory]
    [InlineData(AiProviderKinds.OpenAi, true)]
    [InlineData(AiProviderKinds.OpenAiLocal, false)]
    public async Task OpenAi_AsksForTheTokenCountOnlyInTheCloud(string kind, bool asked)
    {
        var handler = new FakeHandler("""
            data: {"choices":[{"delta":{"content":"a"},"finish_reason":"stop"}],"usage":null}

            data: {"choices":[],"usage":{"prompt_tokens":5,"completion_tokens":2}}

            data: [DONE]
            """);

        var result = await new OpenAiChatProvider(kind, new HttpClient(handler)).CompleteAsync(Request(Cloud), null, Token);

        Assert.Equal((5, 2), (result.Value.InputTokens, result.Value.OutputTokens));
        using var sent = JsonDocument.Parse(handler.SentBody);
        Assert.Equal(asked, sent.RootElement.TryGetProperty("stream_options", out var options) && options.GetProperty("include_usage").GetBoolean());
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
