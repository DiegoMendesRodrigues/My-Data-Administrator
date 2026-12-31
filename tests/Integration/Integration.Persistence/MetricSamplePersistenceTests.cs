using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Persistence;

namespace MyDataAdministrator.IntegrationTests.Persistence;

/// <summary>Metric samples in the local database: round trip, retention and removal with the connection (ADR-MDA-043).</summary>
public sealed class MetricSamplePersistenceTests() : LocalDatabaseTestBase(22)
{
    [Fact]
    public async Task Samples_RoundTripOldestFirst_AndPruneByAgeAndCount()
    {
        using var services = await CreateAsync();
        await using var scope = services.CreateAsyncScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        var repo = scope.ServiceProvider.GetRequiredService<IMetricSampleRepository>();
        var profile = NewProfile();
        await profiles.AddAsync(profile, Ct);
        var now = Time.GetUtcNow();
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
        await repo.AddRangeAsync(profile.Id, [new("connections", 1, "instantaneous", Time.GetUtcNow())], Ct);

        await profiles.DeleteAsync(profile.Id, Ct);

        Assert.Empty((await repo.ListAsync(profile.Id, Time.GetUtcNow().AddDays(-1), 10, Ct)).Value);
    }
}
