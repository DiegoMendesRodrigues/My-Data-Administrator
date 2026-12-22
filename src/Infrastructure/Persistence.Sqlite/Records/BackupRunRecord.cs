namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>backup_runs</c> (ADR-MDA-046): path and outcome, never command text or secrets.</summary>
internal sealed class BackupRunRecord
{
    public long Id { get; set; }

    public required string ConnectionId { get; set; }

    public required string Kind { get; set; }

    public required string Path { get; set; }

    public required string Outcome { get; set; }

    public bool? Verified { get; set; }

    public string? ErrorCode { get; set; }

    public required string StartedAtUtc { get; set; }

    public long DurationMilliseconds { get; set; }
}
