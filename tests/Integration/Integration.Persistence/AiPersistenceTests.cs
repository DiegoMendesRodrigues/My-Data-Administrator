using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>AI providers and authorizations in the local database (ADR-MDA-048/049).</summary>
public sealed class AiPersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task ProvidersKeepOnlyAKeyReferenceAndDeletingOneDropsItsAuthorization()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(TimeProvider.System)
            .AddMdaPersistence(new LocalStorageOptions(Path.Combine(_directory, "mda.db")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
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
