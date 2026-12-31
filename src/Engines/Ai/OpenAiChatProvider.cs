using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Ai;

/// <summary>The OpenAI chat completions protocol (server-sent events), spoken by OpenAI and by many local servers.</summary>
internal sealed class OpenAiChatProvider(string kind, HttpClient client, string prefix = "v1/") : IAiProvider
{
    public string Kind => kind;

    public Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiEndpoint endpoint, CancellationToken cancellationToken) =>
        AiHttp.SendAsync<IReadOnlyList<string>>(
            client,
            AiHttp.Json(HttpMethod.Get, AiHttp.Combine(endpoint.Endpoint, prefix + "models"), bearer: endpoint.ApiKey),
            async (response, token) => Result<IReadOnlyList<string>>.Success(await AiHttp.ReadNamesAsync(response, "data", "id", token)),
            cancellationToken);

    public Task<Result<AiCompletion>> CompleteAsync(AiChatRequest request, IAiTextSink? sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var messages = request.Messages.Select(m => new { role = m.Role, content = m.Text });

        // These only count the tokens of a stream when asked; a local server or another service may not know the option.
        object body = kind is AiProviderKinds.OpenAi or AiProviderKinds.DeepSeek or AiProviderKinds.Gemini
            ? new { model = request.Model, stream = true, stream_options = new { include_usage = true }, messages }
            : new { model = request.Model, stream = true, messages };
        return AiHttp.SendAsync<AiCompletion>(
            client,
            AiHttp.Json(HttpMethod.Post, AiHttp.Combine(request.Endpoint.Endpoint, prefix + "chat/completions"), body, request.Endpoint.ApiKey),
            async (response, token) =>
            {
                var answer = new StringBuilder();
                int? input = null;
                int? output = null;
                var finished = false;
                var cut = false;
                await foreach (var line in AiHttp.ReadLinesAsync(response, token))
                {
                    if (!line.StartsWith("data:", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var data = line[5..].Trim();
                    if (data == "[DONE]")
                    {
                        finished = true;
                        break;
                    }

                    using var document = JsonDocument.Parse(data);
                    var root = document.RootElement;
                    if (root.TryGetProperty("error", out _))
                    {
                        throw new InvalidDataException("The server reported an error.");
                    }

                    if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
                    {
                        input = usage.TryGetProperty("prompt_tokens", out var p) && p.TryGetInt32(out var pn) ? pn : input;
                        output = usage.TryGetProperty("completion_tokens", out var c) && c.TryGetInt32(out var cn) ? cn : output;
                    }

                    if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                    {
                        var choice = choices[0];
                        if (choice.TryGetProperty("delta", out var delta) && delta.TryGetProperty("content", out var content))
                        {
                            AiHttp.Append(answer, content.GetString(), sink);
                        }

                        if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                        {
                            finished = true;
                            // "model_length" and "error" are Mistral's; "insufficient_system_resource" and "aborted" are DeepSeek's.
                            cut |= reason.GetString() is "length" or "content_filter" or "model_length" or "error"
                                or "insufficient_system_resource" or "aborted";
                        }
                    }
                }

                return finished && !cut ? new AiCompletion(answer.ToString(), input, output) : throw new InvalidDataException("The answer was cut off.");
            },
            cancellationToken);
    }
}
