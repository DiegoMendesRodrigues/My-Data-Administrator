using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>A local scheduled task (ADR-MDA-047): a read-only query or a backup, on an interval, daily or weekly.</summary>
/// <param name="Id">Task id.</param>
/// <param name="ConnectionId">The connection it runs on.</param>
/// <param name="Name">Name shown to the user.</param>
/// <param name="Kind"><c>query</c> or <c>backup</c>.</param>
/// <param name="Payload">The read-only statement, or the backup path.</param>
/// <param name="ScheduleKind"><c>interval</c>, <c>daily</c> or <c>weekly</c>.</param>
/// <param name="IntervalSeconds">Seconds between runs (interval).</param>
/// <param name="TimeOfDayMinutes">Minutes after local midnight (daily and weekly).</param>
/// <param name="DayOfWeek">0 (Sunday) to 6 (weekly).</param>
/// <param name="Enabled">Whether it runs.</param>
/// <param name="TimeoutSeconds">Limit of one attempt.</param>
/// <param name="MaxAttempts">Attempts per run, 1 to 5.</param>
/// <param name="RetryWaitSeconds">Wait between attempts.</param>
/// <param name="AllowProduction">Set by the user at creation to let a backup run on a production connection.</param>
/// <param name="NextRunUtc">When it runs next.</param>
/// <param name="CreatedAtUtc">When it was created.</param>
public sealed record ScheduledTask(
    Guid Id,
    ConnectionId ConnectionId,
    string Name,
    string Kind,
    string Payload,
    string ScheduleKind,
    int IntervalSeconds,
    int TimeOfDayMinutes,
    int DayOfWeek,
    bool Enabled,
    int TimeoutSeconds,
    int MaxAttempts,
    int RetryWaitSeconds,
    bool AllowProduction,
    DateTimeOffset? NextRunUtc,
    DateTimeOffset CreatedAtUtc);

/// <summary>One run of a task.</summary>
/// <param name="Id">Row id.</param>
/// <param name="TaskId">The task.</param>
/// <param name="ConnectionId">The connection.</param>
/// <param name="TaskName">The name of the task when it ran.</param>
/// <param name="StartedAtUtc">When it started.</param>
/// <param name="DurationMilliseconds">How long it took.</param>
/// <param name="Outcome"><c>succeeded</c>, <c>failed</c>, <c>skipped</c> (no open session) or <c>missed</c> (the application was closed).</param>
/// <param name="Attempts">How many attempts were made.</param>
/// <param name="ErrorCode">Error code of a failure; never the message of the server.</param>
/// <param name="Rows">Rows read by a query task.</param>
public sealed record ScheduledRun(long Id, Guid TaskId, ConnectionId ConnectionId, string TaskName, DateTimeOffset StartedAtUtc, long DurationMilliseconds, string Outcome, int Attempts, string? ErrorCode, long? Rows);

/// <summary>Local storage of scheduled tasks and their history.</summary>
public interface IScheduleRepository
{
    /// <summary>Tasks of a connection, or of all.</summary>
    Task<Result<IReadOnlyList<ScheduledTask>>> ListTasksAsync(ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>Adds a task; fails when the connection does not exist.</summary>
    Task<Result<Unit>> AddTaskAsync(ScheduledTask task, CancellationToken cancellationToken);

    /// <summary>Replaces <c>Enabled</c> and <c>NextRunUtc</c> of a task; <c>NotFound</c> when it does not exist.</summary>
    Task<Result<Unit>> UpdateTaskAsync(ScheduledTask task, CancellationToken cancellationToken);

    /// <summary>Removes a task and its runs.</summary>
    Task<Result<Unit>> DeleteTaskAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Records a run.</summary>
    Task<Result<Unit>> AddRunAsync(ScheduledRun run, CancellationToken cancellationToken);

    /// <summary>Runs, newest first, of a task or of all.</summary>
    Task<Result<IReadOnlyList<ScheduledRun>>> ListRunsAsync(Guid? taskId, ConnectionId? connectionId, int max, CancellationToken cancellationToken);

    /// <summary>Removes runs before <paramref name="olderThanUtc"/>, then the oldest beyond <paramref name="maxEntries"/>.</summary>
    Task<Result<int>> PurgeRunsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken);
}
