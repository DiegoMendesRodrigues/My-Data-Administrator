using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>
/// Collects the counters of a server into the local history and builds the series (RF-MDA-051, ADR-MDA-043). Cumulative
/// counters are stored as read and shown as rates between two samples (a reset of the server makes a negative step, which is
/// dropped). Nothing here touches the SQL history, the audit trail or the logs.
/// </summary>
internal sealed class MetricsUseCases(
    ISessionManager sessions,
    IMetricSampleRepository samples,
    TimeProvider timeProvider) : IMetricsUseCases
{
    internal const int IntervalSeconds = 30;
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    internal const int MaxEntries = 250_000;
    private const int MaxPoints = 20_000;

    public async Task<Result<int>> CollectAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider)
        {
            return Error.Unsupported("monitor.unsupported", "This connector has no metrics.");
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                var rows = await MonitoringUseCases.ReadRowsAsync(handle, provider.BuildMetricsCommand(), linked.Token);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<int>.Cancelled() : rows.Error!;
                }

                var now = timeProvider.GetUtcNow();
                var read = new List<MetricSample>();
                foreach (var row in rows.Value)
                {
                    if (MonitoringUseCases.Text(row, "metric") is { Length: > 0 } name
                        && row.TryGetValue("value", out var raw) && raw is not null and not DBNull
                        && double.TryParse(Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
                        && double.IsFinite(value))
                    {
                        read.Add(new MetricSample(name, value, MonitoringUseCases.Text(row, "granularity") ?? MonitorGranularity.Instantaneous, now));
                    }
                }

                if (read.Count == 0)
                {
                    return 0;
                }

                var saved = await samples.AddRangeAsync(handle.Context.ConnectionId, read, linked.Token);
                return saved.IsFailure ? saved.Error! : read.Count;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<int>.Cancelled();
            }
        }
    }

    public async Task<Result<MetricsReportDto>> GetReportAsync(Guid sessionId, TimeSpan window, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider)
        {
            return new MetricsReportDto([], "server", "unsupported", IntervalSeconds);
        }

        window = window <= TimeSpan.Zero || window > Retention ? Retention : window;
        var listed = await samples.ListAsync(handle.Context.ConnectionId, timeProvider.GetUtcNow() - window, MaxPoints * 5, cancellationToken);
        if (listed.IsFailure)
        {
            return listed.Error!;
        }

        var series = new List<MetricSeriesDto>();
        foreach (var group in listed.Value.GroupBy(s => s.Metric))
        {
            var ordered = group.OrderBy(s => s.SampledAtUtc).ToArray();
            switch (group.Key)
            {
                case MetricNames.TransactionsTotal:
                    series.Add(Build(MetricNames.TransactionsPerSecond, "per_second", MonitorGranularity.Sampled, Rates(ordered)));
                    break;
                case MetricNames.Connections or MetricNames.ActiveSessions:
                    series.Add(Build(group.Key, "count", MonitorGranularity.Instantaneous, Points(ordered)));
                    break;
                case MetricNames.CacheHitRatio:
                    series.Add(Build(group.Key, "percent", MonitorGranularity.Cumulative, Points(ordered)));
                    break;
                case MetricNames.DatabaseSizeBytes:
                    series.Add(Build(group.Key, "bytes", MonitorGranularity.Instantaneous, Points(ordered)));
                    break;
            }
        }

        series = series.Where(s => s.Points.Count > 0).OrderBy(s => OrderOf(s.Metric)).ToList();
        return new MetricsReportDto(series, provider.Origin, series.Count == 0 ? "no_samples" : null, IntervalSeconds);
    }

    public Task<Result<int>> PurgeAsync(CancellationToken cancellationToken) =>
        samples.PurgeAsync(timeProvider.GetUtcNow() - Retention, MaxEntries, cancellationToken);

    private static int OrderOf(string metric) => metric switch
    {
        MetricNames.Connections => 0,
        MetricNames.ActiveSessions => 1,
        MetricNames.TransactionsPerSecond => 2,
        MetricNames.CacheHitRatio => 3,
        _ => 4,
    };

    private static List<MetricPointDto> Points(MetricSample[] ordered) => ordered.Select(s => new MetricPointDto(s.SampledAtUtc, s.Value)).ToList();

    private static List<MetricPointDto> Rates(MetricSample[] ordered)
    {
        var points = new List<MetricPointDto>();
        for (var i = 1; i < ordered.Length; i++)
        {
            var seconds = (ordered[i].SampledAtUtc - ordered[i - 1].SampledAtUtc).TotalSeconds;
            var delta = ordered[i].Value - ordered[i - 1].Value;
            if (seconds > 0 && delta >= 0)
            {
                points.Add(new MetricPointDto(ordered[i].SampledAtUtc, delta / seconds));
            }
        }

        return points;
    }

    private static MetricSeriesDto Build(string metric, string unit, string granularity, List<MetricPointDto> points)
    {
        if (points.Count > MaxPoints)
        {
            var step = (int)Math.Ceiling(points.Count / (double)MaxPoints);
            points = points.Where((_, i) => i % step == 0 || i == points.Count - 1).ToList();
        }

        return new MetricSeriesDto(
            metric, unit, granularity, points,
            points.Count > 0 ? points[^1].Value : null,
            points.Count > 1 ? points[^1].Value - points[0].Value : null);
    }
}

/// <summary>Reads the counters of every open session on a timer (ADR-MDA-043); skips the sessions whose connector has no metrics.</summary>
internal sealed class MetricsCollectionLoop(
    ISessionManager sessions,
    Microsoft.Extensions.DependencyInjection.IServiceScopeFactory scopes,
    ILogger<MetricsCollectionLoop> logger) : IMetricsCollectionLoop
{
    private const int PurgeEveryTicks = 120;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var ticks = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(MetricsUseCases.IntervalSeconds));
        try
        {
            // Also at the start: an application that is never open for a whole hour would otherwise never purge.
            await PurgeAsync(cancellationToken);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await TickAsync(cancellationToken);
                if (++ticks % PurgeEveryTicks == 0)
                {
                    await PurgeAsync(cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The application is closing.
        }
    }

    /// <summary>
    /// One round: every connection with an open session is read once (the samples belong to the connection, so a second session
    /// of it only counts when the first one could not be read); a failure of one is only logged.
    /// </summary>
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        var collected = new HashSet<ConnectionId>();
        // The samples are the connection's: a session in its own database is read before one in another (ADR-MDA-072).
        foreach (var descriptor in sessions.GetActiveSessions().OrderBy(d => d.Database is not null))
        {
            if (descriptor.State != Domain.Connections.SessionState.Open || collected.Contains(descriptor.ConnectionId))
            {
                continue;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                using var scope = scopes.CreateScope();
                var useCases = scope.ServiceProvider.GetService(typeof(IMetricsUseCases)) as IMetricsUseCases;
                if (useCases is not null)
                {
                    var result = await useCases.CollectAsync(descriptor.SessionId.Value, timeout.Token);
                    if (result.IsFailure && !result.IsCancelled && result.Error!.Code != "monitor.unsupported")
                    {
                        logger.LogDebug("Metrics of a session were not collected: {Code}", result.Error.Code);
                    }

                    if (result.IsSuccess)
                    {
                        collected.Add(descriptor.ConnectionId);
                    }

                    if (result.IsSuccess && scope.ServiceProvider.GetService(typeof(IAlertUseCases)) is IAlertUseCases alerts)
                    {
                        await alerts.EvaluateAsync(descriptor.SessionId.Value, timeout.Token);
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug("Metrics of a session timed out");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Metrics of a session failed");
            }
        }
    }

    private async Task PurgeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            if (scope.ServiceProvider.GetService(typeof(IMetricsUseCases)) is IMetricsUseCases useCases)
            {
                await useCases.PurgeAsync(cancellationToken);
            }

            if (scope.ServiceProvider.GetService(typeof(IAlertUseCases)) is IAlertUseCases alerts)
            {
                await alerts.PurgeAsync(cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Metrics retention could not run");
        }
    }
}
