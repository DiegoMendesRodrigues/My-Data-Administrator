using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Ai;

/// <summary>The Anthropic Messages API (server-sent events), by HTTP (ADR-MDA-051).</summary>
internal sealed class AnthropicProvider(HttpClient client) : IAiProvider
{
    // Thinking counts towards this limit on current models, so it is generous; the answer is streamed.
    private const int MaxTokens = 32_000;
    private const string Version = "2023-06-01";

    public string Kind => AiProviderKinds.Anthropic;

    public Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiEndpoint endpoint, CancellationToken cancellationToken) =>
        AiHttp.SendAsync<IReadOnlyList<string>>(
            client,
            Request(HttpMethod.Get, AiHttp.Combine(endpoint.Endpoint, "v1/models?limit=1000"), null, endpoint.ApiKey),
            async (response, token) => Result<IReadOnlyList<string>>.Success(await AiHttp.ReadNamesAsync(response, "data", "id", token)),
            cancellationToken);

    public Task<Result<AiCompletion>> CompleteAsync(AiChatRequest request, IAiTextSink? sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new
        {
            model = request.Model,
            max_tokens = MaxTokens,
            stream = true,
            system = string.Join("\n\n", request.Messages.Where(m => m.Role == AiRoles.System).Select(m => m.Text)),
            messages = request.Messages.Where(m => m.Role != AiRoles.System).Select(m => new { role = m.Role, content = m.Text }),
        };
        return AiHttp.SendAsync<AiCompletion>(
            client,
            Request(HttpMethod.Post, AiHttp.Combine(request.Endpoint.Endpoint, "v1/messages"), body, request.Endpoint.ApiKey),
            async (response, token) =>
            {
                var answer = new StringBuilder();
                int? input = null;
                int? output = null;
                string? stop = null;
                var finished = false;
                await foreach (var line in AiHttp.ReadLinesAsync(response, token))
                {
                    if (!line.StartsWith("data:", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    using var document = JsonDocument.Parse(line[5..].Trim());
                    var root = document.RootElement;
                    switch (root.GetProperty("type").GetString())
                    {
                        case "message_start":
                            input = Tokens(root.GetProperty("message"), "input_tokens");
                            break;
                        case "content_block_delta" when root.GetProperty("delta") is var delta && delta.GetProperty("type").GetString() == "text_delta":
                            AiHttp.Append(answer, delta.GetProperty("text").GetString(), sink);
                            break;
                        case "message_delta":
                            stop = root.GetProperty("delta").TryGetProperty("stop_reason", out var reason) ? reason.GetString() : stop;
                            output = Tokens(root, "output_tokens") ?? output;
                            break;
                        case "message_stop":
                            finished = true;
                            break;
                        case "error":
                            throw new InvalidDataException("The server reported an error.");
                    }
                }

                if (stop == "refusal")
                {
                    return new Error("ai.refused", "The model declined to answer this request.", ErrorCategory.Provider);
                }

                return finished && stop is not ("max_tokens" or "model_context_window_exceeded")
                    ? new AiCompletion(answer.ToString(), input, output)
                    : throw new InvalidDataException("The answer was cut off.");
            },
            cancellationToken);
    }

    private static int? Tokens(JsonElement element, string name) =>
        element.TryGetProperty("usage", out var usage) && usage.TryGetProperty(name, out var value) && value.TryGetInt32(out var count) ? count : null;

    private static HttpRequestMessage Request(HttpMethod method, Uri uri, object? body, string? apiKey)
    {
        var request = AiHttp.Json(method, uri, body);
        request.Headers.TryAddWithoutValidation("anthropic-version", Version);
        if (apiKey is not null)
        {
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        }

        return request;
    }
}
