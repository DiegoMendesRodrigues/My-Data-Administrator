namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>alert_rules</c> (ADR-MDA-045).</summary>
internal sealed class AlertRuleRecord
{
    public required string Id { get; set; }

    public required string ConnectionId { get; set; }

    public required string Metric { get; set; }

    public required string Comparator { get; set; }

    public double Threshold { get; set; }

    public int WindowSeconds { get; set; }

    public bool Enabled { get; set; }

    public bool Firing { get; set; }

    public bool Dismissed { get; set; }

    public string? SilencedUntilUtc { get; set; }

    public required string CreatedAtUtc { get; set; }
}

/// <summary>Row of <c>alert_events</c> (ADR-MDA-045): a change of state, with a number and no text.</summary>
internal sealed class AlertEventRecord
{
    public long Id { get; set; }

    public required string RuleId { get; set; }

    public required string ConnectionId { get; set; }

    public required string Metric { get; set; }

    public required string State { get; set; }

    public double Value { get; set; }

    public required string AtUtc { get; set; }
}
