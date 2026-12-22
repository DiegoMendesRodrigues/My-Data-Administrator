namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

/// <summary>Row of <c>scheduled_tasks</c> (ADR-MDA-047). The payload is a read-only statement or a backup path chosen by the user.</summary>
internal sealed class ScheduledTaskRecord
{
    public required string Id { get; set; }

    public required string ConnectionId { get; set; }

    public required string Name { get; set; }

    public required string Kind { get; set; }

    public required string Payload { get; set; }

    public required string ScheduleKind { get; set; }

    public int IntervalSeconds { get; set; }

    public int TimeOfDayMinutes { get; set; }

    public int DayOfWeek { get; set; }

    public bool Enabled { get; set; }

    public int TimeoutSeconds { get; set; }

    public int MaxAttempts { get; set; }

    public int RetryWaitSeconds { get; set; }

    public bool AllowProduction { get; set; }

    public string? NextRunUtc { get; set; }

    public required string CreatedAtUtc { get; set; }
}

/// <summary>Row of <c>scheduled_runs</c> (ADR-MDA-047): outcome, duration and an error code; never a message of the server.</summary>
internal sealed class ScheduledRunRecord
{
    public long Id { get; set; }

    public required string TaskId { get; set; }

    public required string ConnectionId { get; set; }

    public required string TaskName { get; set; }

    public required string StartedAtUtc { get; set; }

    public long DurationMilliseconds { get; set; }

    public required string Outcome { get; set; }

    public int Attempts { get; set; }

    public string? ErrorCode { get; set; }

    public long? Rows { get; set; }
}
