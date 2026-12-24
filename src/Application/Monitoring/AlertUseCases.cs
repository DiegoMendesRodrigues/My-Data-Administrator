using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>
/// Local alert rules (RF-MDA-053, ADR-MDA-045). A rule fires when every point of the metric in its window breaks the limit
/// (and the points cover the window), resolves when that stops, and a silenced rule does not fire anew. Evaluation reads only
/// the local history; nothing is sent anywhere and no SQL text is involved.
/// </summary>
internal sealed class AlertUseCases(
    IAlertRepository repository,
    IMetricsUseCases metrics,
    ISessionManager sessions,
    AlertSignal signal,
    TimeProvider timeProvider) : IAlertUseCases
{
    internal const int MaxRulesPerConnection = 50;
    internal const int MaxWindowSeconds = 86_400;
    internal static readonly TimeSpan EventRetention = TimeSpan.FromDays(30);
    internal const int MaxEvents = 2_000;

    private static readonly HashSet<string> Metrics =
    [
        MetricNames.Connections, MetricNames.ActiveSessions, MetricNames.TransactionsPerSecond, MetricNames.CacheHitRatio, MetricNames.DatabaseSizeBytes,
    ];

    public async Task<Result<IReadOnlyList<AlertRuleDto>>> ListRulesAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var rules = await repository.ListRulesAsync(connectionId is { } id ? new ConnectionId(id) : null, cancellationToken);
        return rules.IsFailure ? rules.Error! : rules.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<AlertRuleDto>> CreateRuleAsync(CreateAlertRuleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Metrics.Contains(request.Metric))
        {
            return Error.Validation("alert.metric_invalid", "This metric cannot be watched.");
        }

        if (request.Comparator is not ("gt" or "lt"))
        {
            return Error.Validation("alert.comparator_invalid", "The comparator must be greater-than or less-than.");
        }

        if (!double.IsFinite(request.Threshold))
        {
            return Error.Validation("alert.threshold_invalid", "The limit must be a finite number.");
        }

        if (request.WindowSeconds is < 0 or > MaxWindowSeconds)
        {
            return Error.Validation("alert.window_invalid", "The window must be between 0 and 24 hours.");
        }

        var connection = new ConnectionId(request.ConnectionId);
        var existing = await repository.ListRulesAsync(connection, cancellationToken);
        if (existing.IsFailure)
        {
            return existing.Error!;
        }

        if (existing.Value.Count >= MaxRulesPerConnection)
        {
            return Error.Validation("alert.too_many_rules", "This connection already has the maximum number of rules.");
        }

        var rule = new AlertRule(Guid.NewGuid(), connection, request.Metric, request.Comparator, request.Threshold, request.WindowSeconds, true, false, null, timeProvider.GetUtcNow());
        var added = await repository.AddRuleAsync(rule, cancellationToken);
        return added.IsFailure ? added.Error! : ToDto(rule);
    }

    public async Task<Result<Unit>> SetEnabledAsync(Guid ruleId, bool enabled, CancellationToken cancellationToken)
    {
        var rule = await FindAsync(ruleId, cancellationToken);
        if (rule.IsFailure)
        {
            return rule.Error!;
        }

        var current = rule.Value;
        if (!enabled && current.Firing)
        {
            await RecordAsync(current, "resolved", 0, cancellationToken);
        }

        var updated = await repository.UpdateRuleAsync(current with { Enabled = enabled, Firing = enabled && current.Firing, Dismissed = enabled && current.Dismissed }, cancellationToken);
        await RefreshSignalAsync(cancellationToken);
        return updated;
    }

    public async Task<Result<Unit>> DismissAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        var rule = await FindAsync(ruleId, cancellationToken);
        if (rule.IsFailure || !rule.Value.Firing)
        {
            return rule.IsFailure ? rule.Error! : Result.Success();
        }

        var updated = await repository.UpdateRuleAsync(rule.Value with { Dismissed = true }, cancellationToken);
        await RefreshSignalAsync(cancellationToken);
        return updated;
    }

    public async Task<Result<Unit>> SilenceAsync(Guid ruleId, TimeSpan? duration, CancellationToken cancellationToken)
    {
        var rule = await FindAsync(ruleId, cancellationToken);
        if (rule.IsFailure)
        {
            return rule.Error!;
        }

        if (duration is { } d && (d <= TimeSpan.Zero || d > TimeSpan.FromDays(30)))
        {
            return Error.Validation("alert.silence_invalid", "The silence must last up to 30 days.");
        }

        return await repository.UpdateRuleAsync(rule.Value with { SilencedUntilUtc = duration is { } span ? timeProvider.GetUtcNow() + span : null }, cancellationToken);
    }

    public async Task<Result<Unit>> DeleteRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        var deleted = await repository.DeleteRuleAsync(ruleId, cancellationToken);
        await RefreshSignalAsync(cancellationToken);
        return deleted;
    }

    public async Task<Result<IReadOnlyList<AlertEventDto>>> ListEventsAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var events = await repository.ListEventsAsync(connectionId is { } id ? new ConnectionId(id) : null, MaxEvents, cancellationToken);
        return events.IsFailure
            ? events.Error!
            : events.Value.Select(e => new AlertEventDto(e.RuleId, e.ConnectionId.Value, e.Metric, e.State, e.Value, e.AtUtc)).ToArray();
    }

    public async Task<Result<int>> EvaluateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var listed = await repository.ListRulesAsync(handle.Context.ConnectionId, cancellationToken);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        var now = timeProvider.GetUtcNow();
        var changes = 0;
        var reports = new Dictionary<TimeSpan, Result<MetricsReportDto>>(); // rules with the same window read the samples once
        foreach (var rule in listed.Value.Where(r => r.Enabled))
        {
            var window = TimeSpan.FromSeconds(rule.WindowSeconds + MetricsUseCases.IntervalSeconds);
            if (!reports.TryGetValue(window, out var report))
            {
                reports[window] = report = await metrics.GetReportAsync(sessionId, window, cancellationToken);
            }

            if (report.IsFailure)
            {
                continue;
            }

            var points = report.Value.Series.FirstOrDefault(s => s.Metric == rule.Metric)?.Points
                .Where(p => p.AtUtc >= now - window).ToArray() ?? [];
            if (points.Length == 0)
            {
                continue;
            }

            var holds = Holds(rule, points, now);
            var latest = points[^1].Value;
            if (holds && !rule.Firing && !(rule.SilencedUntilUtc is { } until && until > now))
            {
                await repository.UpdateRuleAsync(rule with { Firing = true, Dismissed = false }, cancellationToken);
                await RecordAsync(rule, "fired", latest, cancellationToken);
                changes++;
            }
            else if (!holds && rule.Firing)
            {
                await repository.UpdateRuleAsync(rule with { Firing = false, Dismissed = false }, cancellationToken);
                await RecordAsync(rule, "resolved", latest, cancellationToken);
                changes++;
            }
        }

        if (changes > 0)
        {
            await RefreshSignalAsync(cancellationToken);
        }

        return changes;
    }

    public async Task<Result<int>> PurgeAsync(CancellationToken cancellationToken)
    {
        var purged = await repository.PurgeEventsAsync(timeProvider.GetUtcNow() - EventRetention, MaxEvents, cancellationToken);
        await RefreshSignalAsync(cancellationToken);
        return purged;
    }

    private static bool Holds(AlertRule rule, MetricPointDto[] points, DateTimeOffset now)
    {
        bool Breaks(double value) => rule.Comparator == "gt" ? value > rule.Threshold : value < rule.Threshold;

        // The newest reading must be recent (the collection keeps going), every reading in the window must break the limit,
        // and the readings must cover the window, so one spike does not fire a rule that asks for five minutes.
        var covered = (points[^1].AtUtc - points[0].AtUtc).TotalSeconds >= rule.WindowSeconds - MetricsUseCases.IntervalSeconds;
        return (now - points[^1].AtUtc).TotalSeconds <= 2 * MetricsUseCases.IntervalSeconds && covered && points.All(p => Breaks(p.Value));
    }

    private async Task<Result<AlertRule>> FindAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        var rules = await repository.ListRulesAsync(null, cancellationToken);
        if (rules.IsFailure)
        {
            return rules.Error!;
        }

        return rules.Value.FirstOrDefault(r => r.Id == ruleId) is { } rule
            ? rule
            : Error.NotFound("alert.not_found", "The rule does not exist.");
    }

    private Task<Result<Unit>> RecordAsync(AlertRule rule, string state, double value, CancellationToken cancellationToken) =>
        repository.AddEventAsync(new AlertEvent(0, rule.Id, rule.ConnectionId, rule.Metric, state, value, timeProvider.GetUtcNow()), cancellationToken);

    private async Task RefreshSignalAsync(CancellationToken cancellationToken)
    {
        var count = await repository.CountFiringAsync(cancellationToken);
        if (count.IsSuccess)
        {
            signal.Set(count.Value);
        }
    }

    private static AlertRuleDto ToDto(AlertRule r) => new(r.Id, r.ConnectionId.Value, r.Metric, r.Comparator, r.Threshold, r.WindowSeconds, r.Enabled, r.Firing, r.SilencedUntilUtc, r.Dismissed);
}
