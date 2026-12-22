using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Metric collection and series: derived rates, empty reasons and the loop (RF-MDA-051, ADR-MDA-043).</summary>
public sealed class MetricsUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly MemorySamples _samples = new();
    private double _transactions = 1000;

    public MetricsUseCasesTests()
    {
        _connector.Monitoring = new StubMonitoring();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Answer()));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private QueryExecutionResult Answer() => new(
        [new QueryResultSet(
            new[] { "metric", "value", "granularity" }.Select(c => new ColumnDefinition(c, "text", typeof(object), true)).ToArray(),
            Rows(
                new object?[] { "connections", 4.0, "instantaneous" },
                new object?[] { "transactions_total", _transactions, "cumulative" },
                new object?[] { "database_size_bytes", 2048L, "instantaneous" },
                new object?[] { "bad", double.NaN, "instantaneous" }))],
        null, TimeSpan.Zero, null);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(params object?[][] rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    private MetricsUseCases UseCases() => new(_sessions, _samples, _time);

    private Guid Open() => _sessions.Add(_connector).Session.Descriptor.SessionId.Value;

    [Fact]
    public async Task Collect_StoresTheSamples_AndSkipsWhatIsNotANumber()
    {
        var count = await UseCases().CollectAsync(Open(), Ct);

        Assert.Equal(3, count.Value);
        Assert.Equal(["connections", "transactions_total", "database_size_bytes"], _samples.Items.Select(s => s.Metric));
        Assert.All(_samples.Items, s => Assert.Equal(_time.GetUtcNow(), s.SampledAtUtc));
    }

    [Fact]
    public async Task Report_TurnsTheCumulativeCounterIntoARate_AndDropsAReset()
    {
        var session = Open();
        var useCases = UseCases();
        await useCases.CollectAsync(session, Ct);
        _time.Advance(TimeSpan.FromSeconds(30));
        _transactions = 1600;
        await useCases.CollectAsync(session, Ct);
        _time.Advance(TimeSpan.FromSeconds(30));
        _transactions = 50;
        await useCases.CollectAsync(session, Ct);

        var report = (await useCases.GetReportAsync(session, TimeSpan.FromHours(1), Ct)).Value;

        Assert.Null(report.EmptyReason);
        Assert.Equal("server", report.Origin);
        var rate = report.Series.Single(s => s.Metric == MetricNames.TransactionsPerSecond);
        Assert.Equal(MonitorGranularity.Sampled, rate.Granularity);
        Assert.Equal(20, Assert.Single(rate.Points).Value);
        var size = report.Series.Single(s => s.Metric == MetricNames.DatabaseSizeBytes);
        Assert.Equal("bytes", size.Unit);
        Assert.Equal(3, size.Points.Count);
        Assert.Equal(0, size.Change);
        Assert.Equal(MetricNames.Connections, report.Series[0].Metric);
    }

    [Fact]
    public async Task Report_SaysWhyThereIsNothing()
    {
        var session = Open();
        Assert.Equal("no_samples", (await UseCases().GetReportAsync(session, TimeSpan.FromHours(1), Ct)).Value.EmptyReason);

        _connector.Monitoring = null;
        Assert.Equal("unsupported", (await UseCases().GetReportAsync(session, TimeSpan.FromHours(1), Ct)).Value.EmptyReason);
        Assert.Equal("monitor.unsupported", (await UseCases().CollectAsync(session, Ct)).Error!.Code);
    }

    [Fact]
    public async Task Loop_CollectsEveryOpenSession_AndAFailureOfOneDoesNotStopTheRest()
    {
        var first = Open();
        _sessions.Add(new FakeConnector());
        var services = new ServiceCollection().AddScoped<IMetricsUseCases>(_ => UseCases()).BuildServiceProvider();
        var loop = new MetricsCollectionLoop(_sessions, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<MetricsCollectionLoop>.Instance);

        await loop.TickAsync(Ct);

        Assert.NotEmpty(_samples.Items);
        Assert.NotEqual(Guid.Empty, first);
    }

    [Fact]
    public async Task Loop_CollectsAConnectionOnce_EvenWithTwoSessions()
    {
        Open();
        var services = new ServiceCollection().AddScoped<IMetricsUseCases>(_ => UseCases()).BuildServiceProvider();
        var loop = new MetricsCollectionLoop(_sessions, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<MetricsCollectionLoop>.Instance);
        await loop.TickAsync(Ct);
        var one = _samples.Items.Count;
        var connection = Assert.Single(_sessions.GetActiveSessions()).ConnectionId;
        _sessions.AddFor(connection, _connector);
        Assert.Equal(2, _sessions.GetActiveSessions().Count);
        _samples.Items.Clear();

        await loop.TickAsync(Ct);

        Assert.True(one > 0);
        Assert.Equal(one, _samples.Items.Count);
    }

    [Fact]
    public async Task Loop_PurgesWhenItStarts_NotOnlyAfterAnHour()
    {
        var services = new ServiceCollection().AddScoped<IMetricsUseCases>(_ => UseCases()).BuildServiceProvider();
        var loop = new MetricsCollectionLoop(_sessions, services.GetRequiredService<IServiceScopeFactory>(), NullLogger<MetricsCollectionLoop>.Instance);
        using var closing = new CancellationTokenSource();

        var running = loop.RunAsync(closing.Token);
        await closing.CancelAsync();
        await running;

        Assert.NotNull(_samples.LastPurge);
    }

    [Fact]
    public async Task Purge_AppliesSevenDaysAndTheCap()
    {
        await UseCases().PurgeAsync(Ct);

        Assert.Equal((_time.GetUtcNow() - TimeSpan.FromDays(7), 250_000), _samples.LastPurge);
    }

}

internal sealed class MemorySamples : IMetricSampleRepository
{
    public List<MetricSample> Items { get; } = [];

    public (DateTimeOffset, int)? LastPurge { get; private set; }

    public Task<Result<Unit>> AddRangeAsync(ConnectionId connectionId, IReadOnlyList<MetricSample> samples, CancellationToken cancellationToken)
    {
        Items.AddRange(samples);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<MetricSample>>> ListAsync(ConnectionId connectionId, DateTimeOffset sinceUtc, int max, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MetricSample>>.Success(Items.Where(s => s.SampledAtUtc >= sinceUtc).ToArray()));

    public Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        LastPurge = (olderThanUtc, maxEntries);
        return Task.FromResult(Result<int>.Success(0));
    }
}
