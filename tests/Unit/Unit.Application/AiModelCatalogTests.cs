using MyDataAdministrator.Application.Ai;
using MyDataAdministrator.Application.Contracts.Ai;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The cost shown before sending, from the shipped price list (ADR-MDA-051).</summary>
public sealed class AiModelCatalogTests
{
    [Theory]
    [InlineData(100_000, 0.01, 0.50)]
    [InlineData(200_000, 0.10, 2.50)]
    public void Haiku_CostsMoreAboveItsTier(int tokens, double input, double outputPerMillion)
    {
        var estimate = AiModelCatalog.Estimate(AiProviderKinds.Anthropic, "claude-haiku-5-5", tokens);

        Assert.Equal(new AiCostEstimate((decimal)input, (decimal)outputPerMillion, AiModelCatalog.CollectedOn), estimate);
    }

    [Fact]
    public void AnUnknownModel_ShowsNoCost() => Assert.Null(AiModelCatalog.Estimate(AiProviderKinds.OpenAi, "other", 10));
}
