using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Ai;

/// <summary>Ollama's own API: <c>/api/tags</c> and <c>/api/chat</c> with one JSON object per line.</summary>
internal sealed class OllamaProvider(HttpClient client) : IAiProvider
{
    public string Kind => AiProviderKinds.Ollama;

    public Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiEndpoint endpoint, CancellationToken cancellationToken) =>
        AiHttp.SendAsync<IReadOnlyList<string>>(
            client,
            AiHttp.Json(HttpMethod.Get, AiHttp.Combine(endpoint.Endpoint, "api/tags")),
            async (response, token) => Result<IReadOnlyList<string>>.Success(await AiHttp.ReadNamesAsync(response, "models", "name", token)),
            cancellationToken);

    public Task<Result<AiCompletion>> CompleteAsync(AiChatRequest request, IAiTextSink? sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new { model = request.Model, stream = true, messages = request.Messages.Select(m => new { role = m.Role, content = m.Text }) };
        return AiHttp.SendAsync<AiCompletion>(
            client,
            AiHttp.Json(HttpMethod.Post, AiHttp.Combine(request.Endpoint.Endpoint, "api/chat"), body),
            async (response, token) =>
            {
                var answer = new StringBuilder();
                await foreach (var line in AiHttp.ReadLinesAsync(response, token))
                {
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    if (root.TryGetProperty("error", out _))
                    {
                        throw new InvalidDataException("The server reported an error.");
                    }

                    if (root.TryGetProperty("message", out var message) && message.TryGetProperty("content", out var content))
                    {
                        AiHttp.Append(answer, content.GetString(), sink);
                    }

                    if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                    {
                        return new AiCompletion(answer.ToString(), Number(root, "prompt_eval_count"), Number(root, "eval_count"));
                    }
                }

                // The stream ended before the server said it was done: a partial answer is not an answer.
                throw new InvalidDataException("The answer was cut off.");
            },
            cancellationToken);
    }

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;
}
