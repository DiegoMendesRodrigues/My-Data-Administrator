using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyDataAdministrator.Application.Abstractions.Ai;
using MyDataAdministrator.Application.Contracts.Ai;

namespace MyDataAdministrator.Engines.Ai;

/// <summary>Registers the AI engine.</summary>
public static class AiServiceCollectionExtensions
{
    /// <summary>Registers the provider adapters and their registry.</summary>
    public static IServiceCollection AddMdaAi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ILocalAiDetector, LocalAiDetector>();
        services.TryAddSingleton<IAiProviderRegistry>(_ => CreateRegistry());
        return services;
    }

    internal static AiProviderRegistry CreateRegistry()
    {
        var local = new HttpClient(AiHttp.CreateLocalHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        var remote = new HttpClient(AiHttp.CreateRemoteHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        return new AiProviderRegistry(
            [
                new OllamaProvider(local),
                new OpenAiChatProvider(AiProviderKinds.OpenAiLocal, local),
                new AnthropicProvider(remote),
                new OpenAiChatProvider(AiProviderKinds.OpenAi, remote),
                new OpenAiChatProvider(AiProviderKinds.DeepSeek, remote, prefix: string.Empty),
                new OpenAiChatProvider(AiProviderKinds.Gemini, remote, prefix: string.Empty),
                new OpenAiChatProvider(AiProviderKinds.Mistral, remote),
            ]);
    }
}

internal sealed class AiProviderRegistry(IReadOnlyList<IAiProvider> providers) : IAiProviderRegistry
{
    public IAiProvider? Find(string kind) => providers.FirstOrDefault(p => p.Kind == kind);
}
