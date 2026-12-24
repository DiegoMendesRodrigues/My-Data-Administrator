using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Local alert rules: validation, firing, resolving and silence (RF-MDA-053, ADR-MDA-045).</summary>
public sealed class AlertUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryAlerts _repo = new();
    private readonly AlertSignal _signal = new();
    private readonly FakeMetrics _metrics = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AlertUseCases UseCases() => new(_repo, _metrics, _sessions, _signal, _time);

    private (Guid Session, Guid Connection) Open()
    {
        var handle = _sessions.Add(_connector);
        return (handle.Session.Descriptor.SessionId.Value, handle.Session.Descriptor.ConnectionId.Value);
    }

    /// <summary>Points of the series, one every 30 s ending now.</summary>
    private void Series(params double[] values)
    {
        var now = _time.GetUtcNow();
        _metrics.Points = values.Select((v, i) => new MetricPointDto(now.AddSeconds(-30 * (values.Length - 1 - i)), v)).ToArray();
    }

    private static CreateAlertRuleRequest Rule(Guid connection, int window = 60) => new(connection, MetricNames.Connections, "gt", 100, window);

    [Theory]
    [InlineData("nope", "gt", 1, 0, "alert.metric_invalid")]
    [InlineData("connections", "eq", 1, 0, "alert.comparator_invalid")]
    [InlineData("connections", "gt", double.NaN, 0, "alert.threshold_invalid")]
    [InlineData("connections", "gt", 1, 90_000, "alert.window_invalid")]
    [InlineData("transactions_total", "gt", 1, 0, "alert.metric_invalid")]
    public async Task Create_RefusesWhatCannotBeEvaluated(string metric, string comparator, double threshold, int window, string code)
    {
        var result = await UseCases().CreateRuleAsync(new CreateAlertRuleRequest(Guid.NewGuid(), metric, comparator, threshold, window), Ct);

        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public async Task Rule_FiresWhenTheWholeWindowBreaksTheLimit_AndResolvesWhenItStops()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        await uc.CreateRuleAsync(Rule(connection), Ct);

        Series(150, 160, 170);
        Assert.Equal(1, (await uc.EvaluateAsync(session, Ct)).Value);
        Assert.Equal(1, _signal.Firing);

        Series(150, 160, 20);
        Assert.Equal(1, (await uc.EvaluateAsync(session, Ct)).Value);
        Assert.Equal(0, _signal.Firing);
        Assert.Equal(["fired", "resolved"], _repo.Events.Select(e => e.State));
    }

    [Fact]
    public async Task RulesOfTheSameWindow_ReadTheSamplesOnce()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        await uc.CreateRuleAsync(Rule(connection), Ct);
        await uc.CreateRuleAsync(Rule(connection) with { Threshold = 200 }, Ct);
        await uc.CreateRuleAsync(Rule(connection, window: 30), Ct);
        Series(150, 160, 170);

        Assert.Equal(2, (await uc.EvaluateAsync(session, Ct)).Value);
        Assert.Equal(2, _metrics.Reports);
    }

    [Fact]
    public async Task OneSpike_DoesNotFireARuleThatAsksForAWindow()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        await uc.CreateRuleAsync(Rule(connection, window: 300), Ct);

        Series(10, 10, 500);

        Assert.Equal(0, (await uc.EvaluateAsync(session, Ct)).Value);
        Assert.Empty(_repo.Events);
    }

    [Fact]
    public async Task StaleReadings_DoNotFire()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        await uc.CreateRuleAsync(Rule(connection, window: 0), Ct);
        Series(500);
        _time.Advance(TimeSpan.FromSeconds(50));

        Assert.Equal(0, (await uc.EvaluateAsync(session, Ct)).Value);
    }

    [Fact]
    public async Task SilencedRule_DoesNotFireAnew_ButFiresAfterTheSilenceEnds()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        var rule = (await uc.CreateRuleAsync(Rule(connection), Ct)).Value;
        await uc.SilenceAsync(rule.Id, TimeSpan.FromMinutes(10), Ct);
        Series(150, 160, 170);

        Assert.Equal(0, (await uc.EvaluateAsync(session, Ct)).Value);

        _time.Advance(TimeSpan.FromMinutes(11));
        Series(150, 160, 170);
        Assert.Equal(1, (await uc.EvaluateAsync(session, Ct)).Value);
    }

    [Fact]
    public async Task TurningAFiringRuleOff_ResolvesItAndClearsTheSignal()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        var rule = (await uc.CreateRuleAsync(Rule(connection), Ct)).Value;
        Series(150, 160, 170);
        await uc.EvaluateAsync(session, Ct);

        await uc.SetEnabledAsync(rule.Id, false, Ct);

        Assert.Equal(0, _signal.Firing);
        Assert.Equal("resolved", _repo.Events[^1].State);
    }

    [Fact]
    public async Task DismissedFiring_LeavesTheStatusBar_UntilTheRuleFiresAgain()
    {
        var (session, connection) = Open();
        var uc = UseCases();
        var rule = (await uc.CreateRuleAsync(Rule(connection), Ct)).Value;
        Series(150, 160, 170);
        await uc.EvaluateAsync(session, Ct);

        await uc.DismissAsync(rule.Id, Ct);

        Assert.Equal(0, _signal.Firing);
        Assert.True((await uc.ListRulesAsync(connection, Ct)).Value[0].Dismissed);
        Series(1, 1, 1);
        await uc.EvaluateAsync(session, Ct);
        Series(150, 160, 170);
        await uc.EvaluateAsync(session, Ct);
        Assert.Equal(1, _signal.Firing);
    }

    [Fact]
    public async Task Create_StopsAtTheLimitPerConnection()
    {
        var (_, connection) = Open();
        var uc = UseCases();
        for (var i = 0; i < AlertUseCases.MaxRulesPerConnection; i++)
        {
            Assert.True((await uc.CreateRuleAsync(Rule(connection), Ct)).IsSuccess);
        }

        Assert.Equal("alert.too_many_rules", (await uc.CreateRuleAsync(Rule(connection), Ct)).Error!.Code);
    }

    private sealed class FakeMetrics : IMetricsUseCases
    {
        public int Reports { get; private set; }

        public MetricPointDto[] Points { get; set; } = [];

        public Task<Result<int>> CollectAsync(Guid sessionId, CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(1));

        public Task<Result<MetricsReportDto>> GetReportAsync(Guid sessionId, TimeSpan window, CancellationToken cancellationToken)
        {
            Reports++;
            return Task.FromResult(Result<MetricsReportDto>.Success(new MetricsReportDto([new(MetricNames.Connections, "count", "instantaneous", Points, null, null)], "server", null, 30)));
        }

        public Task<Result<int>> PurgeAsync(CancellationToken cancellationToken) => Task.FromResult(Result<int>.Success(0));
    }
}

internal sealed class MemoryAlerts : IAlertRepository
{
    public List<AlertRule> Rules { get; } = [];

    public List<AlertEvent> Events { get; } = [];

    public Task<Result<IReadOnlyList<AlertRule>>> ListRulesAsync(ConnectionId? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<AlertRule>>.Success(Rules.Where(r => connectionId is null || r.ConnectionId == connectionId).ToArray()));

    public Task<Result<Unit>> AddRuleAsync(AlertRule rule, CancellationToken cancellationToken)
    {
        Rules.Add(rule);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> UpdateRuleAsync(AlertRule rule, CancellationToken cancellationToken)
    {
        var index = Rules.FindIndex(r => r.Id == rule.Id);
        if (index < 0)
        {
            return Task.FromResult<Result<Unit>>(Error.NotFound("alert.not_found", "x"));
        }

        Rules[index] = rule;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteRuleAsync(Guid id, CancellationToken cancellationToken)
    {
        Rules.RemoveAll(r => r.Id == id);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> AddEventAsync(AlertEvent alertEvent, CancellationToken cancellationToken)
    {
        Events.Add(alertEvent);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<AlertEvent>>> ListEventsAsync(ConnectionId? connectionId, int max, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<AlertEvent>>.Success(Events.AsEnumerable().Reverse().Take(max).ToArray()));

    public Task<Result<int>> CountFiringAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(Rules.Count(r => r.Enabled && r.Firing && !r.Dismissed)));

    public Task<Result<int>> PurgeEventsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(0));
}
