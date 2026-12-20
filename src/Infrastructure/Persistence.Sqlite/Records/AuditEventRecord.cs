namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>audit_events</c> (DADS §14.3, ADR-MDA-016). Never holds SQL text, parameters or values.</summary>
internal sealed class AuditEventRecord
{
    public required string Id { get; set; }

    public string? ConnectionId { get; set; }

    public required string Operation { get; set; }

    public string? Target { get; set; }

    public required string Outcome { get; set; }

    public required string OccurredAtUtc { get; set; }

    public required string CorrelationId { get; set; }

    public string? DetailsJson { get; set; }
}
