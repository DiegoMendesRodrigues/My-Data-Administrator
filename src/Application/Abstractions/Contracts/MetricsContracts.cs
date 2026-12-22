namespace MyDataAdministrator.Application.Contracts.Monitoring;

/// <summary>Names and units of the metrics (ADR-MDA-043).</summary>
public static class MetricNames
{
    /// <summary>Open client sessions.</summary>
    public const string Connections = "connections";

    /// <summary>Sessions running a statement.</summary>
    public const string ActiveSessions = "active_sessions";

    /// <summary>Transactions per second, derived from the server's cumulative counter between two samples.</summary>
    public const string TransactionsPerSecond = "transactions_per_second";

    /// <summary>Share of page reads served from memory, since the server started or its statistics were reset.</summary>
    public const string CacheHitRatio = "cache_hit_ratio";

    /// <summary>Size of all databases, in bytes.</summary>
    public const string DatabaseSizeBytes = "database_size_bytes";

    /// <summary>The cumulative counter the rate is derived from; stored, never shown as is.</summary>
    public const string TransactionsTotal = "transactions_total";
}

/// <summary>One point of a series.</summary>
/// <param name="AtUtc">When it was read.</param>
/// <param name="Value">The value.</param>
public sealed record MetricPointDto(DateTimeOffset AtUtc, double Value);

/// <summary>A series of one metric.</summary>
/// <param name="Metric">See <see cref="MetricNames"/>.</param>
/// <param name="Unit"><c>count</c>, <c>percent</c>, <c>bytes</c> or <c>per_second</c>.</param>
/// <param name="Granularity">See <see cref="MonitorGranularity"/>: <c>sampled</c> for derived rates.</param>
/// <param name="Points">The points, oldest first.</param>
/// <param name="Latest">The last value, if any.</param>
/// <param name="Change">The last value minus the first one in the window (growth), if there are two points.</param>
public sealed record MetricSeriesDto(string Metric, string Unit, string Granularity, IReadOnlyList<MetricPointDto> Points, double? Latest, double? Change);

/// <summary>The series of a connection in a window.</summary>
/// <param name="Series">The series that have points.</param>
/// <param name="Origin">Where the numbers come from.</param>
/// <param name="EmptyReason"><c>no_samples</c> or <c>unsupported</c> when there is nothing to show; the interface says why.</param>
/// <param name="SampleIntervalSeconds">How often the collector reads while a session is open.</param>
public sealed record MetricsReportDto(IReadOnlyList<MetricSeriesDto> Series, string Origin, string? EmptyReason, int SampleIntervalSeconds);
