using MyDataAdministrator.Application.Contracts.Ai;

namespace MyDataAdministrator.Application.Ai;

/// <summary>
/// Prices in US dollars per million tokens, shipped with the application. Only models checked against the provider's own
/// price list are here; the others show no cost.
/// </summary>
internal static class AiModelCatalog
{
    internal static readonly DateOnly CollectedOn = new(2026, 12, 22);

    // Source: platform.claude.com/docs/en/about-claude/pricing. Haiku 5.5 is the price up to HaikuTier input tokens.
    private static readonly Dictionary<(string Kind, string Model), (decimal Input, decimal Output)> Prices = new()
    {
        [(AiProviderKinds.Anthropic, "claude-fable-5-2")] = (8m, 40m),
        [(AiProviderKinds.Anthropic, "claude-opus-5-6")] = (4m, 20m),
        [(AiProviderKinds.Anthropic, "claude-sonnet-5-6")] = (2m, 10m),
        [(AiProviderKinds.Anthropic, "claude-haiku-5-5")] = (0.10m, 0.50m),
    };

    private const int HaikuTier = 100_000;

    public static AiCostEstimate? Estimate(string kind, string model, int inputTokens)
    {
        if (!Prices.TryGetValue((kind, model), out var price))
        {
            return null;
        }

        if (model == "claude-haiku-5-5" && inputTokens > HaikuTier)
        {
            price = (0.50m, 2.50m);
        }

        return new AiCostEstimate(inputTokens * price.Input / 1_000_000m, price.Output, CollectedOn);
    }
}
