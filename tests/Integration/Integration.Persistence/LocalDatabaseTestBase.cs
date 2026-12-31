using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>A local database in a folder of its own, removed at the end, with the clock stopped at a day of December 2026.</summary>
public abstract class LocalDatabaseTestBase(int day) : IDisposable
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected string Folder { get; } = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));

    protected string DatabasePath => Path.Combine(Folder, "mda.db");

    protected FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, day, 12, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Folder))
        {
            TestFolder.Delete(Folder);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>The services of the persistence, with the database already migrated.</summary>
    protected async Task<ServiceProvider> CreateAsync(ILoggerFactory? loggers = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(loggers ?? NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(Time)
            .AddMdaPersistence(new LocalStorageOptions(DatabasePath))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        var initialized = await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct);
        Assert.True(initialized.IsSuccess);
        return services;
    }

    protected ConnectionProfile NewProfile() =>
        ConnectionProfile.Create(
            "Sales", new ConnectorId("sqlite"), EnvironmentKind.Test, AuthenticationKind.None,
            "db.local", null, null, null, readOnly: false, requireTls: true, 15, Time.GetUtcNow()).Value;
}
