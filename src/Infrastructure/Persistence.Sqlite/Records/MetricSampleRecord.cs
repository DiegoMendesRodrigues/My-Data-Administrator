namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>metric_samples</c> (ADR-MDA-043). Only a name, a number and a time: no text, no object names.</summary>
internal sealed class MetricSampleRecord
{
    public long Id { get; set; }

    public required string ConnectionId { get; set; }

    public required string Metric { get; set; }

    public double Value { get; set; }

    public required string Granularity { get; set; }

    public required string SampledAtUtc { get; set; }
}
