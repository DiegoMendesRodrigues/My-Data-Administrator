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

/// <summary>Alert rules and events in the local database (ADR-MDA-045).</summary>
public sealed class AlertPersistenceTests : IDisposable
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
    public async Task RulesAndEvents_RoundTrip_AndGoAwayWithTheConnection()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IAlertRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var now = _time.GetUtcNow();
        var rule = new AlertRule(Guid.NewGuid(), profile.Id, "connections", "gt", 100, 60, true, false, null, now);

        Assert.True((await repo.AddRuleAsync(rule, Ct)).IsSuccess);
        Assert.True((await repo.UpdateRuleAsync(rule with { Firing = true, SilencedUntilUtc = now.AddHours(1) }, Ct)).IsSuccess);
        await repo.AddEventAsync(new AlertEvent(0, rule.Id, profile.Id, "connections", "fired", 150, now), Ct);

        var stored = Assert.Single((await repo.ListRulesAsync(profile.Id, Ct)).Value);
        Assert.True(stored.Firing);
        Assert.Equal(now.AddHours(1), stored.SilencedUntilUtc);
        Assert.Equal(1, (await repo.CountFiringAsync(Ct)).Value);
        Assert.Equal("fired", Assert.Single((await repo.ListEventsAsync(profile.Id, 10, Ct)).Value).State);

        await profiles.DeleteAsync(profile.Id, Ct);

        Assert.Empty((await repo.ListRulesAsync(null, Ct)).Value);
        Assert.Empty((await repo.ListEventsAsync(null, 10, Ct)).Value);
    }

    [Fact]
    public async Task Rule_ForAMissingConnection_IsRefused_AndEventsArePrunedByAgeAndCount()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IAlertRepository>();
        var now = _time.GetUtcNow();
        Assert.True((await repo.AddRuleAsync(new AlertRule(Guid.NewGuid(), ConnectionId.New(), "connections", "gt", 1, 0, true, false, null, now), Ct)).IsFailure);

        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var rule = new AlertRule(Guid.NewGuid(), profile.Id, "connections", "lt", 1, 0, true, false, null, now);
        await repo.AddRuleAsync(rule, Ct);
        await repo.AddEventAsync(new AlertEvent(0, rule.Id, profile.Id, "connections", "fired", 0, now.AddDays(-40)), Ct);
        await repo.AddEventAsync(new AlertEvent(0, rule.Id, profile.Id, "connections", "resolved", 5, now.AddMinutes(-2)), Ct);
        await repo.AddEventAsync(new AlertEvent(0, rule.Id, profile.Id, "connections", "fired", 0, now), Ct);

        Assert.Equal(1, (await repo.PurgeEventsAsync(now.AddDays(-30), 100, Ct)).Value);
        Assert.Equal(1, (await repo.PurgeEventsAsync(now.AddDays(-30), 1, Ct)).Value);
        Assert.Equal("fired", Assert.Single((await repo.ListEventsAsync(null, 10, Ct)).Value).State);
    }
}
