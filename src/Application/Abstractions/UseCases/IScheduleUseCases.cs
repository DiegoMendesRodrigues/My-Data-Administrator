using MyDataAdministrator.Application.Contracts.Schedule;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>
/// Local scheduling of read-only queries and backups (RF-MDA-055, ADR-MDA-047). It only runs while the application is open and
/// the connection has an open session; a restore or any statement that changes data can never be scheduled.
/// </summary>
public interface IScheduleUseCases
{
    /// <summary>Tasks of a connection, or of all.</summary>
    Task<Result<IReadOnlyList<ScheduledTaskDto>>> ListTasksAsync(Guid? connectionId, CancellationToken cancellationToken);

    /// <summary>Validates and creates a task; a backup task returns its confirmation first.</summary>
    Task<Result<CreateScheduledTaskResultDto>> CreateAsync(CreateScheduledTaskRequest request, CancellationToken cancellationToken);

    /// <summary>Turns a task on (computing its next run) or off.</summary>
    Task<Result<Unit>> SetEnabledAsync(Guid taskId, bool enabled, CancellationToken cancellationToken);

    /// <summary>Deletes a task and its history.</summary>
    Task<Result<Unit>> DeleteAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Runs a task now, outside its schedule.</summary>
    Task<Result<ScheduledRunDto>> RunNowAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>The history, newest first.</summary>
    Task<Result<IReadOnlyList<ScheduledRunDto>>> ListRunsAsync(Guid? taskId, CancellationToken cancellationToken);

    /// <summary>Runs the tasks that are due (called by the loop); returns how many ran.</summary>
    Task<Result<int>> RunDueAsync(CancellationToken cancellationToken);

    /// <summary>Applies the retention of the history.</summary>
    Task<Result<int>> PurgeAsync(CancellationToken cancellationToken);
}

/// <summary>The timer that asks for the due tasks.</summary>
public interface IScheduleLoop
{
    /// <summary>Runs until <paramref name="cancellationToken"/> is cancelled.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
