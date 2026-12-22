using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite.Repositories;

/// <summary>EF Core implementation of <see cref="IScheduleRepository"/>.</summary>
internal sealed class ScheduleRepository(MdaDbContext db) : IScheduleRepository
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public async Task<Result<IReadOnlyList<ScheduledTask>>> ListTasksAsync(ConnectionId? connectionId, CancellationToken cancellationToken)
    {
        var query = db.ScheduledTasks.AsNoTracking();
        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query.OrderBy(x => x.CreatedAtUtc).ToListAsync(cancellationToken);
        return records.Select(r => new ScheduledTask(
            Guid.Parse(r.Id), new ConnectionId(Guid.Parse(r.ConnectionId)), r.Name, r.Kind, r.Payload, r.ScheduleKind, r.IntervalSeconds,
            r.TimeOfDayMinutes, r.DayOfWeek, r.Enabled, r.TimeoutSeconds, r.MaxAttempts, r.RetryWaitSeconds, r.AllowProduction,
            r.NextRunUtc is null ? null : Parse(r.NextRunUtc), Parse(r.CreatedAtUtc))).ToArray();
    }

    public async Task<Result<Unit>> AddTaskAsync(ScheduledTask task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        db.ScheduledTasks.Add(new ScheduledTaskRecord
        {
            Id = task.Id.ToString("D"),
            ConnectionId = task.ConnectionId.Value.ToString("D"),
            Name = task.Name,
            Kind = task.Kind,
            Payload = task.Payload,
            ScheduleKind = task.ScheduleKind,
            IntervalSeconds = task.IntervalSeconds,
            TimeOfDayMinutes = task.TimeOfDayMinutes,
            DayOfWeek = task.DayOfWeek,
            Enabled = task.Enabled,
            TimeoutSeconds = task.TimeoutSeconds,
            MaxAttempts = task.MaxAttempts,
            RetryWaitSeconds = task.RetryWaitSeconds,
            AllowProduction = task.AllowProduction,
            NextRunUtc = task.NextRunUtc is { } next ? Format(next) : null,
            CreatedAtUtc = Format(task.CreatedAtUtc),
        });
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> UpdateTaskAsync(ScheduledTask task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        var id = task.Id.ToString("D");
        var record = await db.ScheduledTasks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            return Error.NotFound("schedule.not_found", "The task does not exist.");
        }

        record.Enabled = task.Enabled;
        record.NextRunUtc = task.NextRunUtc is { } next ? Format(next) : null;
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<Unit>> DeleteTaskAsync(Guid id, CancellationToken cancellationToken)
    {
        var text = id.ToString("D");
        var removed = await db.ScheduledTasks.Where(x => x.Id == text).ExecuteDeleteAsync(cancellationToken);
        return removed == 0 ? Error.NotFound("schedule.not_found", "The task does not exist.") : Result.Success();
    }

    public async Task<Result<Unit>> AddRunAsync(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        db.ScheduledRuns.Add(new ScheduledRunRecord
        {
            TaskId = run.TaskId.ToString("D"),
            ConnectionId = run.ConnectionId.Value.ToString("D"),
            TaskName = run.TaskName,
            StartedAtUtc = Format(run.StartedAtUtc),
            DurationMilliseconds = run.DurationMilliseconds,
            Outcome = run.Outcome,
            Attempts = run.Attempts,
            ErrorCode = run.ErrorCode,
            Rows = run.Rows,
        });
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result<IReadOnlyList<ScheduledRun>>> ListRunsAsync(Guid? taskId, ConnectionId? connectionId, int max, CancellationToken cancellationToken)
    {
        var query = db.ScheduledRuns.AsNoTracking();
        if (taskId is { } task)
        {
            var text = task.ToString("D");
            query = query.Where(x => x.TaskId == text);
        }

        if (connectionId is { } id)
        {
            var text = id.Value.ToString("D");
            query = query.Where(x => x.ConnectionId == text);
        }

        var records = await query.OrderByDescending(x => x.StartedAtUtc).ThenByDescending(x => x.Id).Take(max).ToListAsync(cancellationToken);
        return records.Select(r => new ScheduledRun(
            r.Id, Guid.Parse(r.TaskId), new ConnectionId(Guid.Parse(r.ConnectionId)), r.TaskName, Parse(r.StartedAtUtc),
            r.DurationMilliseconds, r.Outcome, r.Attempts, r.ErrorCode, r.Rows)).ToArray();
    }

    public async Task<Result<int>> PurgeRunsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken)
    {
        var cutoff = Format(olderThanUtc);
        var byAge = await db.ScheduledRuns.Where(x => string.Compare(x.StartedAtUtc, cutoff) < 0).ExecuteDeleteAsync(cancellationToken);
        var boundary = await db.ScheduledRuns.OrderByDescending(x => x.Id).Skip(maxEntries - 1).Select(x => (long?)x.Id).FirstOrDefaultAsync(cancellationToken);
        var byCount = boundary is { } last ? await db.ScheduledRuns.Where(x => x.Id < last).ExecuteDeleteAsync(cancellationToken) : 0;
        return byAge + byCount;
    }

    private async Task<Result<Unit>> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite)
        {
            db.ChangeTracker.Clear();
            return sqlite.SqliteErrorCode == 19
                ? Error.NotFound("connection.not_found", "The connection does not exist.")
                : new Error("storage.write_failed", "The schedule could not be saved.", ErrorCategory.LocalStorage, $"SQLite error {sqlite.SqliteErrorCode}");
        }
    }

    private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.ParseExact(value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
