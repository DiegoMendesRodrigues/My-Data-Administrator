using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>AI providers and authorizations in the local database (ADR-MDA-048/049).</summary>
public sealed class AiPersistenceTests() : LocalDatabaseTestBase(22)
{
    [Fact]
    public async Task ProvidersKeepOnlyAKeyReferenceAndDeletingOneDropsItsAuthorization()
    {
        await using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var providers = scope.ServiceProvider.GetRequiredService<IAiProviderRepository>();
        var consents = scope.ServiceProvider.GetRequiredService<IAiConsentRepository>();
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var provider = new StoredAiProvider(
            Guid.NewGuid(), "anthropic", "Claude", "https://api.anthropic.com/", "m", true, new SecretReference("memory", "reference"), now, now);

        Assert.True((await providers.SaveAsync(provider, Ct)).IsSuccess);
        Assert.True((await consents.SaveAsync(new AiConsent(provider.Id, "HASH", now), Ct)).IsSuccess);

        Assert.Equal(provider, (await providers.FindAsync(provider.Id, Ct)).Value);
        Assert.Equal(new AiConsent(provider.Id, "HASH", now), (await consents.FindAsync(provider.Id, Ct)).Value);
        Assert.True((await providers.DeleteAsync(provider.Id, Ct)).IsSuccess);
        Assert.Null((await consents.FindAsync(provider.Id, Ct)).Value);
    }
}
