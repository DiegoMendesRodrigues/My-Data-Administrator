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

/// <summary>Scheduled tasks and their runs in the local database (ADR-MDA-047).</summary>
public sealed class SchedulePersistenceTests : IDisposable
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
    public async Task TasksAndRuns_RoundTrip_AndGoAwayWithTheConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IScheduleRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var now = _time.GetUtcNow();
        var task = new ScheduledTask(Guid.NewGuid(), profile.Id, "check", "query", "SELECT 1", "daily", 0, 180, 0, true, 30, 3, 10, false, now.AddHours(1), now);

        Assert.True((await repo.AddTaskAsync(task, Ct)).IsSuccess);
        Assert.True((await repo.UpdateTaskAsync(task with { Enabled = false, NextRunUtc = null }, Ct)).IsSuccess);
        await repo.AddRunAsync(new ScheduledRun(0, task.Id, profile.Id, "check", now, 120, "succeeded", 1, null, 7), Ct);
        await repo.AddRunAsync(new ScheduledRun(0, task.Id, profile.Id, "check", now.AddDays(-40), 0, "missed", 0, null, null), Ct);

        var stored = Assert.Single((await repo.ListTasksAsync(profile.Id, Ct)).Value);
        Assert.Equal((false, null, "SELECT 1", 180), (stored.Enabled, stored.NextRunUtc, stored.Payload, stored.TimeOfDayMinutes));
        Assert.Equal(1, (await repo.PurgeRunsAsync(now.AddDays(-30), 100, Ct)).Value);
        Assert.Equal(7L, Assert.Single((await repo.ListRunsAsync(task.Id, null, 10, Ct)).Value).Rows);

        // A new scope, as in the application: the bulk delete above left rows that this context still tracks.
        await using var second = services.CreateAsyncScope();
        await second.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().DeleteAsync(profile.Id, Ct);

        var fresh = second.ServiceProvider.GetRequiredService<IScheduleRepository>();
        Assert.Empty((await fresh.ListTasksAsync(null, Ct)).Value);
        Assert.Empty((await fresh.ListRunsAsync(null, null, 10, Ct)).Value);
    }

    [Fact]
    public async Task Task_ForAMissingConnection_IsRefused()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IScheduleRepository>();

        var result = await repo.AddTaskAsync(new ScheduledTask(Guid.NewGuid(), ConnectionId.New(), "x", "query", "SELECT 1", "interval", 60, 0, 0, true, 30, 1, 0, false, null, _time.GetUtcNow()), Ct);

        Assert.True(result.IsFailure);
    }
}
