namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>migration_runs</c> (ADR-MDA-026). Never holds the script or any value, only its hash and counts.</summary>
internal sealed class MigrationRunRecord
{
    public required string Id { get; set; }

    public string? ConnectionId { get; set; }

    public required string StartedAtUtc { get; set; }

    public required string Status { get; set; }

    public int StepsTotal { get; set; }

    public int StepsApplied { get; set; }

    public bool Destructive { get; set; }

    public required string ScriptHash { get; set; }

    public string? ErrorCode { get; set; }
}
