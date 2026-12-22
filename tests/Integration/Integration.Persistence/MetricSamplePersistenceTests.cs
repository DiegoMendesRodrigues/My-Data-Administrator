using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>Metric samples in the local database: round trip, retention and removal with the connection (ADR-MDA-043).</summary>
public sealed class MetricSamplePersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mda-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private async Task<ServiceProvider> CreateAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddMdaPersistence(new LocalStorageOptions(Path.Combine(_directory, "mda.db")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = services.CreateAsyncScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<LocalDatabaseInitializer>().InitializeAsync(Ct)).IsSuccess);
        return services;
    }

    private ConnectionProfile NewProfile() =>
        ConnectionProfile.Create(
            "Sales", new ConnectorId("sqlite"), EnvironmentKind.Test, AuthenticationKind.None,
            "db.local", null, null, null, readOnly: false, requireTls: true, 15, _time.GetUtcNow()).Value;

    [Fact]
    public async Task Samples_RoundTripOldestFirst_AndPruneByAgeAndCount()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IMetricSampleRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var now = _time.GetUtcNow();
        await repo.AddRangeAsync(profile.Id, [new("connections", 5, "instantaneous", now.AddDays(-9))], Ct);
        await repo.AddRangeAsync(profile.Id, [new("connections", 7, "instantaneous", now.AddMinutes(-2)), new("transactions_total", 100, "cumulative", now.AddMinutes(-2))], Ct);
        await repo.AddRangeAsync(profile.Id, [new("connections", 9, "instantaneous", now)], Ct);

        var listed = (await repo.ListAsync(profile.Id, now.AddHours(-1), 100, Ct)).Value;
        Assert.Equal([7d, 100d, 9d], listed.Select(s => s.Value));
        Assert.Equal(now.AddMinutes(-2), listed[0].SampledAtUtc);

        // Over the limit the newest samples stay, still in time order: the chart must reach the present.
        Assert.Equal([100d, 9d], (await repo.ListAsync(profile.Id, now.AddHours(-1), 2, Ct)).Value.Select(s => s.Value));

        Assert.Equal(1, (await repo.PurgeAsync(now.AddDays(-7), 100, Ct)).Value);
        Assert.Equal(1, (await repo.PurgeAsync(now.AddDays(-7), 2, Ct)).Value);
        Assert.Equal(2, (await repo.ListAsync(profile.Id, now.AddDays(-30), 100, Ct)).Value.Count);
    }

    [Fact]
    public async Task Samples_AreRemovedWithTheirConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IMetricSampleRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        await repo.AddRangeAsync(profile.Id, [new("connections", 1, "instantaneous", _time.GetUtcNow())], Ct);

        await profiles.DeleteAsync(profile.Id, Ct);

        Assert.Empty((await repo.ListAsync(profile.Id, _time.GetUtcNow().AddDays(-1), 10, Ct)).Value);
    }
}
