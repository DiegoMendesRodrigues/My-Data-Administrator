using MyDataAdministrator.Application.Ai;
using MyDataAdministrator.Application.Contracts.Ai;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Every remote service has a fixed address, whatever was typed (ADR-MDA-051 and 058).</summary>
public sealed class AiEndpointTests
{
    [Theory]
    [InlineData(AiProviderKinds.DeepSeek, "https://api.deepseek.com/")]
    [InlineData(AiProviderKinds.Gemini, "https://generativelanguage.googleapis.com/v1beta/openai/")]
    [InlineData(AiProviderKinds.Mistral, "https://api.mistral.ai/")]
    public void ARemoteService_IgnoresTheTypedAddress(string kind, string expected)
    {
        Assert.True(AiProviderKinds.IsRemote(kind));
        Assert.Equal(expected, AiEndpointRules.Resolve(kind, "https://elsewhere.example/").Value.AbsoluteUri);
    }
}
