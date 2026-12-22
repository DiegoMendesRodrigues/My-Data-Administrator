using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>One reading of one counter of a server.</summary>
/// <param name="Metric">Metric name (<c>connections</c>, <c>transactions_total</c>...).</param>
/// <param name="Value">The value.</param>
/// <param name="Granularity"><c>instantaneous</c> or <c>cumulative</c>.</param>
/// <param name="SampledAtUtc">When it was read.</param>
public sealed record MetricSample(string Metric, double Value, string Granularity, DateTimeOffset SampledAtUtc);

/// <summary>Local storage of the metric samples (ADR-MDA-043). Never holds SQL text, names of objects or credentials.</summary>
public interface IMetricSampleRepository
{
    /// <summary>Adds the samples of one reading.</summary>
    Task<Result<Unit>> AddRangeAsync(ConnectionId connectionId, IReadOnlyList<MetricSample> samples, CancellationToken cancellationToken);

    /// <summary>Lists the samples since <paramref name="sinceUtc"/>, oldest first, at most <paramref name="max"/>.</summary>
    Task<Result<IReadOnlyList<MetricSample>>> ListAsync(ConnectionId connectionId, DateTimeOffset sinceUtc, int max, CancellationToken cancellationToken);

    /// <summary>Removes samples before <paramref name="olderThanUtc"/>, then the oldest ones beyond <paramref name="maxEntries"/>. Returns how many were removed.</summary>
    Task<Result<int>> PurgeAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
