using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Schedule;

/// <summary>Kinds of task.</summary>
public static class TaskKinds
{
    /// <summary>A read-only statement; the rows are only counted.</summary>
    public const string Query = "query";

    /// <summary>A backup (never a restore).</summary>
    public const string Backup = "backup";
}

/// <summary>Kinds of schedule.</summary>
public static class ScheduleKinds
{
    /// <summary>Every N seconds.</summary>
    public const string Interval = "interval";

    /// <summary>Every day at a local time.</summary>
    public const string Daily = "daily";

    /// <summary>Every week on a day at a local time.</summary>
    public const string Weekly = "weekly";
}

/// <summary>A task as the interface shows it.</summary>
/// <param name="Id">Task id.</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind"><see cref="TaskKinds"/>.</param>
/// <param name="Payload">The statement or the path.</param>
/// <param name="ScheduleKind"><see cref="ScheduleKinds"/>.</param>
/// <param name="IntervalSeconds">Seconds between runs.</param>
/// <param name="TimeOfDayMinutes">Minutes after local midnight.</param>
/// <param name="DayOfWeek">0 (Sunday) to 6.</param>
/// <param name="Enabled">Whether it runs.</param>
/// <param name="MaxAttempts">Attempts per run.</param>
/// <param name="NextRunUtc">Next run.</param>
public sealed record ScheduledTaskDto(Guid Id, Guid ConnectionId, string Name, string Kind, string Payload, string ScheduleKind, int IntervalSeconds, int TimeOfDayMinutes, int DayOfWeek, bool Enabled, int MaxAttempts, DateTimeOffset? NextRunUtc);

/// <summary>Creates a task. A backup task needs the confirmation of its commands once, now: the first call returns it.</summary>
/// <param name="SessionId">An open session of the connection (needed for the confirmation and the checks).</param>
/// <param name="Name">Name, 1 to 80 characters.</param>
/// <param name="Kind"><see cref="TaskKinds"/>.</param>
/// <param name="Payload">The read-only statement, or the backup path.</param>
/// <param name="ScheduleKind"><see cref="ScheduleKinds"/>.</param>
/// <param name="IntervalSeconds">60 to 604800 (interval).</param>
/// <param name="TimeOfDayMinutes">0 to 1439 (daily, weekly).</param>
/// <param name="DayOfWeek">0 to 6 (weekly).</param>
/// <param name="TimeoutSeconds">1 to 3600.</param>
/// <param name="MaxAttempts">1 to 5.</param>
/// <param name="RetryWaitSeconds">0 to 3600.</param>
/// <param name="AllowProduction">Lets a backup task run on a production connection.</param>
/// <param name="ConfirmationToken">Token of the confirmation, on the second call of a backup task.</param>
public sealed record CreateScheduledTaskRequest(
    Guid SessionId, string Name, string Kind, string Payload, string ScheduleKind, int IntervalSeconds, int TimeOfDayMinutes, int DayOfWeek,
    int TimeoutSeconds, int MaxAttempts, int RetryWaitSeconds, bool AllowProduction, string? ConfirmationToken);

/// <summary>The answer to a creation: the task, or the confirmation to show first.</summary>
/// <param name="Task">The created task.</param>
/// <param name="Confirmation">What to confirm, when nothing was created yet.</param>
public sealed record CreateScheduledTaskResultDto(ScheduledTaskDto? Task, ConfirmationRequestDto? Confirmation);

/// <summary>A run in the history.</summary>
/// <param name="TaskId">The task.</param>
/// <param name="TaskName">Its name.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="DurationMilliseconds">How long.</param>
/// <param name="Outcome"><c>succeeded</c>, <c>failed</c>, <c>skipped</c> or <c>missed</c>.</param>
/// <param name="Attempts">Attempts made.</param>
/// <param name="ErrorCode">Failure code.</param>
/// <param name="Rows">Rows read by a query task.</param>
public sealed record ScheduledRunDto(Guid TaskId, string TaskName, DateTimeOffset StartedAtUtc, long DurationMilliseconds, string Outcome, int Attempts, string? ErrorCode, long? Rows);
