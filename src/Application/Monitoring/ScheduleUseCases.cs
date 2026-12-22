using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Admin;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schedule;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>Remembers which tasks are running, so a run started by hand never overlaps the scheduled one.</summary>
internal sealed class ScheduleRunGuard
{
    private readonly HashSet<Guid> _running = [];

    public bool TryEnter(Guid id)
    {
        lock (_running)
        {
            return _running.Add(id);
        }
    }

    public void Leave(Guid id)
    {
        lock (_running)
        {
            _running.Remove(id);
        }
    }
}

/// <summary>
/// Local scheduling (RF-MDA-055, ADR-MDA-047). Only a read-only single statement or a backup can be scheduled (never a restore or a
/// write); a backup task is confirmed once, at creation, and refused on a read-only profile or on production without the user's flag.
/// A run needs an open session of the connection (otherwise it is <c>skipped</c>), is retried up to the limit, and a run that was
/// due while the application was closed is recorded as <c>missed</c> and not executed late.
/// </summary>
internal sealed class ScheduleUseCases(
    IScheduleRepository repository,
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlCredentialDetector credentials,
    ISqlDialectRegistry dialects,
    IConfirmationTokens confirmationTokens,
    IBackupUseCases backups,
    ScheduleRunGuard guard,
    TimeProvider timeProvider,
    ILogger<ScheduleUseCases> logger) : IScheduleUseCases
{
    internal const int MaxTasksPerConnection = 50;
    internal const int MaxStatementLength = 20_000;
    internal const int MaxRowsCounted = 10_000;
    internal static readonly TimeSpan MissedAfter = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan RunRetention = TimeSpan.FromDays(30);
    internal const int MaxRuns = 5_000;

    public async Task<Result<IReadOnlyList<ScheduledTaskDto>>> ListTasksAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var tasks = await repository.ListTasksAsync(connectionId is { } id ? new ConnectionId(id) : null, cancellationToken);
        return tasks.IsFailure ? tasks.Error! : tasks.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<CreateScheduledTaskResultDto>> CreateAsync(CreateScheduledTaskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invalid = Validate(request);
        if (invalid is not null)
        {
            return invalid;
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var connectionId = handle.Context.ConnectionId;
        var existing = await repository.ListTasksAsync(connectionId, cancellationToken);
        if (existing.IsFailure)
        {
            return existing.Error!;
        }

        if (existing.Value.Count >= MaxTasksPerConnection)
        {
            return Error.Validation("schedule.too_many_tasks", "This connection already has the maximum number of tasks.");
        }

        var payload = request.Payload.Trim();
        if (request.Kind == TaskKinds.Query)
        {
            var check = CheckQuery(handle.Context.ConnectorId.Value, payload);
            if (check is not null)
            {
                return check;
            }
        }
        else
        {
            if (handle.Context.ReadOnly)
            {
                return ApplicationErrors.ReadOnlyViolation;
            }

            if (handle.Context.Environment == EnvironmentKind.Production && !request.AllowProduction)
            {
                return Error.Forbidden("schedule.production_needs_flag", "A backup task on a production connection needs the explicit permission when it is created.");
            }

            var preview = await backups.PreviewAsync(new BackupPreviewRequest(request.SessionId, BackupKinds.Backup, payload), cancellationToken);
            if (preview.IsFailure)
            {
                return preview.Error!;
            }

            var hash = AdminSupport.HashOf("schedule-backup|" + connectionId.Value.ToString("D") + "|" + payload);
            if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash))
            {
                var ticket = confirmationTokens.Issue(request.SessionId, hash);
                return new CreateScheduledTaskResultDto(
                    null,
                    new ConfirmationRequestDto(ticket.Token, payload, StatementIntent.Administrative.ToString(), false, handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc));
            }
        }

        var now = timeProvider.GetUtcNow();
        var task = new ScheduledTask(
            Guid.NewGuid(), connectionId, request.Name.Trim(), request.Kind, payload, request.ScheduleKind, request.IntervalSeconds,
            request.TimeOfDayMinutes, request.DayOfWeek, true, request.TimeoutSeconds, request.MaxAttempts, request.RetryWaitSeconds,
            request.AllowProduction, null, now);
        task = task with { NextRunUtc = ScheduleCalculator.Next(task, now, timeProvider.LocalTimeZone) };
        var added = await repository.AddTaskAsync(task, cancellationToken);
        return added.IsFailure ? added.Error! : new CreateScheduledTaskResultDto(ToDto(task), null);
    }

    public async Task<Result<Unit>> SetEnabledAsync(Guid taskId, bool enabled, CancellationToken cancellationToken)
    {
        var task = await FindAsync(taskId, cancellationToken);
        if (task.IsFailure)
        {
            return task.Error!;
        }

        var next = enabled ? ScheduleCalculator.Next(task.Value, timeProvider.GetUtcNow(), timeProvider.LocalTimeZone) : (DateTimeOffset?)null;
        return await repository.UpdateTaskAsync(task.Value with { Enabled = enabled, NextRunUtc = next }, cancellationToken);
    }

    public Task<Result<Unit>> DeleteAsync(Guid taskId, CancellationToken cancellationToken) => repository.DeleteTaskAsync(taskId, cancellationToken);

    public async Task<Result<ScheduledRunDto>> RunNowAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var task = await FindAsync(taskId, cancellationToken);
        if (task.IsFailure)
        {
            return task.Error!;
        }

        if (!guard.TryEnter(taskId))
        {
            return Error.Conflict("schedule.already_running", "This task is already running.");
        }

        try
        {
            return ToDto(await ExecuteAsync(task.Value, cancellationToken));
        }
        finally
        {
            guard.Leave(taskId);
        }
    }

    public async Task<Result<IReadOnlyList<ScheduledRunDto>>> ListRunsAsync(Guid? taskId, CancellationToken cancellationToken)
    {
        var runs = await repository.ListRunsAsync(taskId, null, 200, cancellationToken);
        return runs.IsFailure ? runs.Error! : runs.Value.Select(ToDto).ToArray();
    }

    public async Task<Result<int>> RunDueAsync(CancellationToken cancellationToken)
    {
        var tasks = await repository.ListTasksAsync(null, cancellationToken);
        if (tasks.IsFailure)
        {
            return tasks.Error!;
        }

        var ran = 0;
        foreach (var due in tasks.Value.Where(t => IsDue(t, timeProvider.GetUtcNow())))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The runs before this one may have taken minutes: the user may have deleted, disabled or run this task meanwhile.
            var current = await FindAsync(due.Id, cancellationToken);
            var now = timeProvider.GetUtcNow();
            if (current.IsFailure || !IsDue(current.Value, now))
            {
                continue;
            }

            var task = current.Value;
            if (now - task.NextRunUtc!.Value > MissedAfter)
            {
                // The application was closed (or busy) when it was due: it is recorded, not run late.
                await repository.AddRunAsync(new ScheduledRun(0, task.Id, task.ConnectionId, task.Name, task.NextRunUtc.Value, 0, "missed", 0, null, null), cancellationToken);
                await repository.UpdateTaskAsync(task with { NextRunUtc = ScheduleCalculator.Next(task, now, timeProvider.LocalTimeZone) }, cancellationToken);
                continue;
            }

            if (!guard.TryEnter(task.Id))
            {
                continue;
            }

            try
            {
                await ExecuteAsync(task, cancellationToken);
                ran++;
            }
            finally
            {
                guard.Leave(task.Id);
            }
        }

        return ran;
    }

    private static bool IsDue(ScheduledTask task, DateTimeOffset now) => task.Enabled && task.NextRunUtc is { } next && next <= now;

    public Task<Result<int>> PurgeAsync(CancellationToken cancellationToken) =>
        repository.PurgeRunsAsync(timeProvider.GetUtcNow() - RunRetention, MaxRuns, cancellationToken);

    private async Task<ScheduledRun> ExecuteAsync(ScheduledTask task, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var clock = Stopwatch.StartNew();
        var handle = FindOpenSession(task.ConnectionId);
        string outcome;
        string? code = null;
        long? rows = null;
        var attempts = 0;
        if (handle is null)
        {
            outcome = "skipped";
            code = "schedule.no_session";
        }
        else
        {
            outcome = "failed";
            while (attempts < task.MaxAttempts && outcome != "succeeded")
            {
                attempts++;
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(task.TimeoutSeconds));
                    (var ok, code, rows) = await AttemptAsync(task, handle, timeout.Token);
                    outcome = ok ? "succeeded" : "failed";
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    code = "schedule.timeout";
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "A scheduled task failed");
                    code = "schedule.unexpected";
                }

                if (outcome != "succeeded" && attempts < task.MaxAttempts && task.RetryWaitSeconds > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(task.RetryWaitSeconds), timeProvider, cancellationToken);
                }
            }
        }

        clock.Stop();
        var run = new ScheduledRun(0, task.Id, task.ConnectionId, task.Name, started, clock.ElapsedMilliseconds, outcome, attempts, outcome == "succeeded" ? null : code, rows);
        await repository.AddRunAsync(run, CancellationToken.None);

        // The task is read again: disabling it while it ran must not be undone by the state it had at the start.
        if (await FindAsync(task.Id, CancellationToken.None) is { IsSuccess: true } latest)
        {
            var next = latest.Value.Enabled ? ScheduleCalculator.Next(latest.Value, timeProvider.GetUtcNow(), timeProvider.LocalTimeZone) : (DateTimeOffset?)null;
            await repository.UpdateTaskAsync(latest.Value with { NextRunUtc = next }, CancellationToken.None);
        }

        return run;
    }

    /// <summary>The first session of the connection that still answers; one whose server went away stays in the list until it is closed.</summary>
    private SessionHandle? FindOpenSession(ConnectionId connectionId)
    {
        foreach (var descriptor in sessions.GetActiveSessions().Where(d => d.ConnectionId == connectionId && d.State == SessionState.Open))
        {
            if (sessions.TryGet(descriptor.SessionId, out var handle))
            {
                return handle;
            }
        }

        return null;
    }

    private async Task<(bool Ok, string? Code, long? Rows)> AttemptAsync(ScheduledTask task, SessionHandle handle, CancellationToken cancellationToken)
    {
        if (task.Kind == TaskKinds.Backup)
        {
            if (handle.Context.ReadOnly)
            {
                return (false, ApplicationErrors.ReadOnlyViolation.Code, null);
            }

            if (handle.Context.Environment == EnvironmentKind.Production && !task.AllowProduction)
            {
                return (false, "schedule.production_needs_flag", null);
            }

            // The confirmation was given once, when the task was created; the use case still asks for its own token, which is redeemed here.
            var sessionId = handle.Session.Descriptor.SessionId.Value;
            var asked = await backups.RunAsync(new BackupRequest(sessionId, BackupKinds.Backup, task.Payload, null), cancellationToken);
            if (asked.IsFailure)
            {
                return (false, asked.IsCancelled ? "schedule.cancelled" : asked.Error!.Code, null);
            }

            var done = asked.Value.Confirmation is { } prompt
                ? await backups.RunAsync(new BackupRequest(sessionId, BackupKinds.Backup, task.Payload, prompt.Token), cancellationToken)
                : asked;
            return done.IsFailure ? (false, done.IsCancelled ? "schedule.cancelled" : done.Error!.Code, null) : (done.Value.Done, done.Value.ErrorCode, null);
        }

        // A query is checked again at every run, so a text that changed meaning (or a connector that changed) never writes.
        var invalid = CheckQuery(handle.Context.ConnectorId.Value, task.Payload);
        if (invalid is not null)
        {
            return (false, invalid.Code, null);
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return (false, ApplicationErrors.SessionNotFound.Code, null);
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var run = await handle.Connector.QueryExecutor.ExecuteAsync(
                handle.Session, new DatabaseCommand(task.Payload, new Dictionary<string, object?>(), task.TimeoutSeconds, true), null, linked.Token);
            if (run.IsFailure)
            {
                return (false, run.IsCancelled ? "schedule.cancelled" : run.Error!.Code, null);
            }

            long count = 0;
            if (run.Value.ResultSets.Count > 0)
            {
                await foreach (var _ in run.Value.ResultSets[0].Rows.WithCancellation(linked.Token))
                {
                    if (++count >= MaxRowsCounted)
                    {
                        break;
                    }
                }
            }

            return (true, null, count);
        }
    }

    private Error? CheckQuery(string connectorId, string text)
    {
        if (text.Length == 0 || text.Length > MaxStatementLength)
        {
            return Error.Validation("schedule.query_invalid", "Give one statement of up to 20000 characters.");
        }

        var split = splitter.Split(dialects.Resolve(connectorId).Id, text);
        if (split.Statements.Count != 1 || !split.IsComplete)
        {
            return Error.Validation("schedule.query_single", "A query task is exactly one complete statement.");
        }

        if (classifier.Classify(connectorId, text) != StatementIntent.Read)
        {
            return Error.Validation("schedule.query_not_read", "Only read-only statements can be scheduled.");
        }

        // The text of a task stays in the local database, where a password must never be (the same rule as the SQL history).
        return credentials.MayContainCredentials(text)
            ? Error.Validation("schedule.query_has_credentials", "The statement may carry a password or key, so it cannot be saved as a task.")
            : null;
    }

    private static Error? Validate(CreateScheduledTaskRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80)
        {
            return Error.Validation("schedule.name_invalid", "The name must have 1 to 80 characters.");
        }

        if (r.Kind is not (TaskKinds.Query or TaskKinds.Backup))
        {
            return Error.Validation("schedule.kind_invalid", "Only queries and backups can be scheduled.");
        }

        if (string.IsNullOrWhiteSpace(r.Payload))
        {
            return Error.Validation("schedule.payload_required", "Give the statement or the path.");
        }

        var scheduleOk = r.ScheduleKind switch
        {
            ScheduleKinds.Interval => r.IntervalSeconds is >= 60 and <= 604_800,
            ScheduleKinds.Daily => r.TimeOfDayMinutes is >= 0 and <= 1439,
            ScheduleKinds.Weekly => r.TimeOfDayMinutes is >= 0 and <= 1439 && r.DayOfWeek is >= 0 and <= 6,
            _ => false,
        };
        if (!scheduleOk)
        {
            return Error.Validation("schedule.schedule_invalid", "The schedule is not valid (interval 1 minute to 7 days, time of day, day of week).");
        }

        return r.TimeoutSeconds is < 1 or > 3600 || r.MaxAttempts is < 1 or > 5 || r.RetryWaitSeconds is < 0 or > 3600
            ? Error.Validation("schedule.limits_invalid", "Timeout must be 1 to 3600 s, attempts 1 to 5 and the wait 0 to 3600 s.")
            : null;
    }

    private async Task<Result<ScheduledTask>> FindAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var tasks = await repository.ListTasksAsync(null, cancellationToken);
        if (tasks.IsFailure)
        {
            return tasks.Error!;
        }

        return tasks.Value.FirstOrDefault(t => t.Id == taskId) is { } task ? task : Error.NotFound("schedule.not_found", "The task does not exist.");
    }

    private static ScheduledTaskDto ToDto(ScheduledTask t) => new(t.Id, t.ConnectionId.Value, t.Name, t.Kind, t.Payload, t.ScheduleKind, t.IntervalSeconds, t.TimeOfDayMinutes, t.DayOfWeek, t.Enabled, t.MaxAttempts, t.NextRunUtc);

    private static ScheduledRunDto ToDto(ScheduledRun r) => new(r.TaskId, r.TaskName, r.StartedAtUtc, r.DurationMilliseconds, r.Outcome, r.Attempts, r.ErrorCode, r.Rows);
}

/// <summary>Asks for the due tasks every 15 s while the application is open (ADR-MDA-047).</summary>
internal sealed class ScheduleLoop(
    Microsoft.Extensions.DependencyInjection.IServiceScopeFactory scopes,
    ILogger<ScheduleLoop> logger) : IScheduleLoop
{
    private const int PurgeEveryTicks = 240;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var ticks = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                // The first round purges too: an application that is never open for a whole hour would otherwise never do it.
                await TickAsync(ticks++ % PurgeEveryTicks == 0, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The application is closing.
        }
    }

    /// <summary>One round; a failure is logged and never stops the loop.</summary>
    internal async Task TickAsync(bool purge, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            if (scope.ServiceProvider.GetService(typeof(IScheduleUseCases)) is IScheduleUseCases useCases)
            {
                await useCases.RunDueAsync(cancellationToken);
                if (purge)
                {
                    await useCases.PurgeAsync(cancellationToken);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A cancellation that is not the closing of the application is a failure of the round too: it must not end the loop.
            logger.LogWarning(ex, "The scheduler round failed");
        }
    }
}
