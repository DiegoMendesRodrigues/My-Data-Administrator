using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schedule;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Local scheduling: validation, runs, retries, missed runs and the next-run calculation (RF-MDA-055, ADR-MDA-047).</summary>
public sealed class ScheduleUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly MemorySchedule _repo = new();
    private readonly FakeBackups _backups = new();
    private readonly IServiceProvider _security;

    public ScheduleUseCasesTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Rows(3)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static QueryExecutionResult Rows(int count) => new(
        [new QueryResultSet([new ColumnDefinition("n", "int", typeof(int), false)], Enumerate(count))], null, TimeSpan.Zero, null);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Enumerate(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return new object?[] { i };
        }

        await Task.CompletedTask;
    }

    private ScheduleUseCases UseCases() => new(
        _repo, _sessions, SqlEngine.Classifier, SqlEngine.Splitter, SqlEngine.Detector, SqlEngine.Dialects, _security.GetRequiredService<IConfirmationTokens>(),
        _backups, new ScheduleRunGuard(), _time, NullLogger<ScheduleUseCases>.Instance);

    private Guid Open(bool readOnly = false, EnvironmentKind environment = EnvironmentKind.Test)
    {
        _sessions.Environment = environment;
        return _sessions.Add(_connector, readOnly).Session.Descriptor.SessionId.Value;
    }

    private static CreateScheduledTaskRequest Query(Guid session, string sql = "SELECT 1", int attempts = 1) =>
        new(session, "check", TaskKinds.Query, sql, ScheduleKinds.Interval, 60, 0, 0, 30, attempts, 0, false, null);

    [Theory]
    [InlineData("DELETE FROM t", "schedule.query_not_read")]
    [InlineData("SELECT 1; SELECT 2", "schedule.query_single")]
    [InlineData("DROP TABLE t", "schedule.query_not_read")]
    [InlineData("SELECT * FROM remote('ana', password => 'x')", "schedule.query_has_credentials")]
    public async Task Create_RefusesAnythingButOneReadOnlyStatement(string sql, string code)
    {
        var result = await UseCases().CreateAsync(Query(Open(), sql), Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(_repo.Tasks);
    }

    [Fact]
    public async Task Create_RefusesInvalidSchedules_AndKindsThatWrite()
    {
        var session = Open();
        var uc = UseCases();

        Assert.Equal("schedule.schedule_invalid", (await uc.CreateAsync(Query(session) with { IntervalSeconds = 10 }, Ct)).Error!.Code);
        Assert.Equal("schedule.kind_invalid", (await uc.CreateAsync(Query(session) with { Kind = "restore" }, Ct)).Error!.Code);
        Assert.Equal("schedule.limits_invalid", (await uc.CreateAsync(Query(session) with { MaxAttempts = 9 }, Ct)).Error!.Code);
    }

    [Fact]
    public async Task RunNow_CountsTheRows_RecordsTheRun_AndSchedulesTheNext()
    {
        var session = Open();
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(session), Ct)).Value.Task!;

        var run = (await uc.RunNowAsync(task.Id, Ct)).Value;

        Assert.Equal(("succeeded", 3L, 1), (run.Outcome, run.Rows, run.Attempts));
        Assert.Equal(_time.GetUtcNow().AddSeconds(60), _repo.Tasks.Single().NextRunUtc);
        Assert.Single(_repo.Runs);
    }

    [Fact]
    public async Task Failure_IsRetriedUpToTheLimit_AndKeepsOnlyTheErrorCode()
    {
        var session = Open();
        var uc = UseCases();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Validation("db.down", "secret message of the server")));
        var task = (await uc.CreateAsync(Query(session, attempts: 3), Ct)).Value.Task!;

        var run = (await uc.RunNowAsync(task.Id, Ct)).Value;

        Assert.Equal(("failed", 3, "db.down"), (run.Outcome, run.Attempts, run.ErrorCode));
        Assert.Equal(3, _connector.Commands.Count);
    }

    [Fact]
    public async Task WithoutAnOpenSession_TheRunIsSkipped()
    {
        var session = Open();
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(session), Ct)).Value.Task!;
        _sessions.Handles.Clear();

        var run = (await uc.RunNowAsync(task.Id, Ct)).Value;

        Assert.Equal(("skipped", "schedule.no_session"), (run.Outcome, run.ErrorCode));
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task RunDue_RunsWhatIsDue_AndRecordsAsMissedWhatWasDueLongAgo()
    {
        var session = Open();
        var uc = UseCases();
        var due = (await uc.CreateAsync(Query(session), Ct)).Value.Task!;
        var late = (await uc.CreateAsync(Query(session) with { Name = "late" }, Ct)).Value.Task!;
        _repo.SetNext(due.Id, _time.GetUtcNow().AddMinutes(-1));
        _repo.SetNext(late.Id, _time.GetUtcNow().AddHours(-2));

        var ran = (await uc.RunDueAsync(Ct)).Value;

        Assert.Equal(1, ran);
        Assert.Equal(["missed", "succeeded"], _repo.Runs.Select(r => r.Outcome).Order());
        Assert.Single(_connector.Commands);
        Assert.All(_repo.Tasks, t => Assert.True(t.NextRunUtc > _time.GetUtcNow()));
    }

    [Fact]
    public async Task BackupTask_AsksOnceAtCreation_ThenRunsWithoutAsking()
    {
        var session = Open();
        var uc = UseCases();
        var request = Query(session) with { Kind = TaskKinds.Backup, Payload = "/b/x.bak" };

        var asked = (await uc.CreateAsync(request, Ct)).Value;
        Assert.Null(asked.Task);
        Assert.NotNull(asked.Confirmation);

        var created = (await uc.CreateAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, Ct)).Value.Task!;
        var run = (await uc.RunNowAsync(created.Id, Ct)).Value;

        Assert.Equal("succeeded", run.Outcome);
        Assert.Equal(2, _backups.Calls);
    }

    [Fact]
    public async Task BackupTask_IsRefusedOnReadOnlyAndOnProductionWithoutTheFlag()
    {
        var readOnly = Open(readOnly: true);
        Assert.True((await UseCases().CreateAsync(Query(readOnly) with { Kind = TaskKinds.Backup, Payload = "/b/x.bak" }, Ct)).IsFailure);

        var production = Open(environment: EnvironmentKind.Production);
        var result = await UseCases().CreateAsync(Query(production) with { Kind = TaskKinds.Backup, Payload = "/b/x.bak" }, Ct);
        Assert.Equal("schedule.production_needs_flag", result.Error!.Code);
    }

    [Fact]
    public void Next_ComputesIntervalDailyAndWeekly()
    {
        var after = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero); // a Tuesday
        ScheduledTask Task(string kind, int interval, int minutes, int day) => new(
            Guid.NewGuid(), ConnectionId.New(), "t", TaskKinds.Query, "SELECT 1", kind, interval, minutes, day, true, 30, 1, 0, false, null, after);

        Assert.Equal(after.AddSeconds(90), ScheduleCalculator.Next(Task(ScheduleKinds.Interval, 90, 0, 0), after, TimeZoneInfo.Utc));
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 3, 0, 0, TimeSpan.Zero), ScheduleCalculator.Next(Task(ScheduleKinds.Daily, 0, 180, 0), after, TimeZoneInfo.Utc));
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 13, 30, 0, TimeSpan.Zero), ScheduleCalculator.Next(Task(ScheduleKinds.Daily, 0, 810, 0), after, TimeZoneInfo.Utc));
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 8, 0, 0, TimeSpan.Zero), ScheduleCalculator.Next(Task(ScheduleKinds.Weekly, 0, 480, 0), after, TimeZoneInfo.Utc)); // Sunday
    }

    private sealed class FakeBackups : IBackupUseCases
    {
        public int Calls { get; private set; }

        public Task<Result<BackupPreviewDto>> PreviewAsync(BackupPreviewRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Result<BackupPreviewDto>.Success(new BackupPreviewDto(["backup"], false, false)));

        public Task<Result<BackupResultDto>> RunAsync(BackupRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result<BackupResultDto>.Success(request.ConfirmationToken is null
                ? new BackupResultDto(false, "query.confirmation_required", "confirm", null, new ConfirmationRequestDto("t", request.Path, "Administrative", false, false, DateTimeOffset.UtcNow.AddMinutes(2)))
                : new BackupResultDto(true, null, null, null, null)));
        }

        public Task<Result<IReadOnlyList<BackupRunDto>>> ListRunsAsync(Guid? connectionId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<BackupRunDto>>.Success([]));
    }

    [Fact]
    public async Task DisablingATaskWhileItRuns_KeepsItDisabled()
    {
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(Open()), Ct)).Value.Task!;
        _connector.OnExecute = async (_, _) =>
        {
            await uc.SetEnabledAsync(task.Id, false, Ct);
            return Rows(1);
        };

        await uc.RunNowAsync(task.Id, Ct);

        var stored = Assert.Single(_repo.Tasks);
        Assert.Equal((false, null), (stored.Enabled, stored.NextRunUtc));
        Assert.Equal("succeeded", Assert.Single(_repo.Runs).Outcome);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("disable")]
    [InlineData("run")]
    public async Task RunDue_SkipsATaskThatChangedWhileTheOneBeforeRan(string change)
    {
        var session = Open();
        var uc = UseCases();
        var first = (await uc.CreateAsync(Query(session, "SELECT 1"), Ct)).Value.Task!;
        var second = (await uc.CreateAsync(Query(session, "SELECT 2"), Ct)).Value.Task!;
        _repo.SetNext(first.Id, _time.GetUtcNow());
        _repo.SetNext(second.Id, _time.GetUtcNow());
        _connector.OnExecute = async (command, _) =>
        {
            if (command.Text == "SELECT 1")
            {
                await (change switch
                {
                    "delete" => uc.DeleteAsync(second.Id, Ct),
                    "disable" => uc.SetEnabledAsync(second.Id, false, Ct),
                    _ => (Task)uc.RunNowAsync(second.Id, Ct),
                });
            }

            return Rows(1);
        };

        var ran = (await uc.RunDueAsync(Ct)).Value;

        Assert.Equal(1, ran);
        Assert.Equal(change == "run" ? 1 : 0, _connector.Commands.Count(c => c.Text == "SELECT 2"));
    }

    [Fact]
    public async Task ATaskNeverOverlapsItself()
    {
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(Open()), Ct)).Value.Task!;
        _repo.SetNext(task.Id, _time.GetUtcNow());
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _connector.OnExecute = async (_, _) =>
        {
            started.SetResult();
            await release.Task;
            return Rows(1);
        };

        var running = uc.RunNowAsync(task.Id, Ct);
        await started.Task;
        var again = await uc.RunNowAsync(task.Id, Ct);
        var due = await uc.RunDueAsync(Ct);
        release.SetResult();

        Assert.Equal("schedule.already_running", again.Error!.Code);
        Assert.Equal(0, due.Value);
        Assert.Equal("succeeded", (await running).Value.Outcome);
        Assert.Single(_connector.Commands);

        // The guard is released: the task can run again.
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Rows(1)));
        Assert.True((await uc.RunNowAsync(task.Id, Ct)).IsSuccess);
    }

    [Fact]
    public async Task ASessionWhoseServerWentAway_DoesNotHideAnotherOpenOne()
    {
        var connection = ConnectionId.New();
        var dead = _sessions.AddFor(connection, _connector);
        var alive = _sessions.AddFor(connection, _connector);
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(alive.Session.Descriptor.SessionId.Value), Ct)).Value.Task!;
        await dead.Session.DisposeAsync();

        Assert.Equal("succeeded", (await uc.RunNowAsync(task.Id, Ct)).Value.Outcome);
    }

    [Fact]
    public async Task ARunAboveItsTimeout_FailsWithItsOwnCode()
    {
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(Open()) with { TimeoutSeconds = 1 }, Ct)).Value.Task!;
        _connector.OnExecute = async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Rows(1);
        };

        var run = (await uc.RunNowAsync(task.Id, Ct)).Value;

        Assert.Equal(("failed", "schedule.timeout"), (run.Outcome, run.ErrorCode));
    }

    [Fact]
    public async Task ADriverThatThrows_FailsTheRunWithoutItsMessage()
    {
        var uc = UseCases();
        var task = (await uc.CreateAsync(Query(Open(), attempts: 2), Ct)).Value.Task!;
        _connector.OnExecute = (_, _) => throw new InvalidOperationException("secret of the driver");

        var run = (await uc.RunNowAsync(task.Id, Ct)).Value;

        Assert.Equal(("failed", "schedule.unexpected", 2), (run.Outcome, run.ErrorCode, run.Attempts));
    }

    [Fact]
    public async Task TheCount_StopsAtTheLimit_AndTheTasksOfAConnectionToo()
    {
        var session = Open();
        var uc = UseCases();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Rows(ScheduleUseCases.MaxRowsCounted + 5)));
        for (var i = 0; i < ScheduleUseCases.MaxTasksPerConnection; i++)
        {
            Assert.True((await uc.CreateAsync(Query(session), Ct)).IsSuccess);
        }

        Assert.Equal("schedule.too_many_tasks", (await uc.CreateAsync(Query(session), Ct)).Error!.Code);
        Assert.Equal(ScheduleUseCases.MaxRowsCounted, (await uc.RunNowAsync(_repo.Tasks[0].Id, Ct)).Value.Rows);
    }

    [Fact]
    public void Next_FollowsTheLocalClock_WhenItChanges()
    {
        // A zone of the test, so that the rules of the system do not matter: one hour ahead from 8 March 02:00 to 1 November 02:00.
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 8),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1));
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(-5), "test", "test", "test", [rule]);
        ScheduledTask Daily(int minutes) => new(
            Guid.NewGuid(), ConnectionId.New(), "t", TaskKinds.Query, "SELECT 1", ScheduleKinds.Daily, 0, minutes, 0, true, 30, 1, 0, false, null, DateTimeOffset.UnixEpoch);

        // 02:30 does not exist on 8 March: it runs at 03:30, one time.
        var skipped = ScheduleCalculator.Next(Daily(150), new DateTimeOffset(2026, 3, 8, 0, 0, 0, TimeSpan.FromHours(-5)), zone);
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 3, 30, 0, TimeSpan.FromHours(-4)), skipped);
        Assert.Equal(new DateTimeOffset(2026, 3, 9, 2, 30, 0, TimeSpan.FromHours(-4)), ScheduleCalculator.Next(Daily(150), skipped, zone));

        // 01:30 happens twice on 1 November: it runs one time.
        var twice = ScheduleCalculator.Next(Daily(90), new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(-4)), zone);
        Assert.Equal(new DateTime(2026, 11, 1, 1, 30, 0), twice.DateTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 1, 30, 0, TimeSpan.FromHours(-5)), ScheduleCalculator.Next(Daily(90), twice, zone));
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task ARoundThatFails_NeverEndsTheLoop(Type exception)
    {
        var rounds = 0;
        using var services = new ServiceCollection()
            .AddScoped<IScheduleUseCases>(_ =>
            {
                rounds++;
                throw (Exception)Activator.CreateInstance(exception)!;
            })
            .BuildServiceProvider();
        var loop = new ScheduleLoop(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<ScheduleLoop>.Instance);

        await loop.TickAsync(purge: false, Ct);
        await loop.TickAsync(purge: false, Ct);

        Assert.Equal(2, rounds);
    }
}

internal sealed class MemorySchedule : IScheduleRepository
{
    public List<ScheduledTask> Tasks { get; } = [];

    public List<ScheduledRun> Runs { get; } = [];

    public void SetNext(Guid id, DateTimeOffset next) => Tasks[Tasks.FindIndex(t => t.Id == id)] = Tasks.First(t => t.Id == id) with { NextRunUtc = next };

    public Task<Result<IReadOnlyList<ScheduledTask>>> ListTasksAsync(ConnectionId? connectionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<ScheduledTask>>.Success(Tasks.Where(t => connectionId is null || t.ConnectionId == connectionId).ToArray()));

    public Task<Result<Unit>> AddTaskAsync(ScheduledTask task, CancellationToken cancellationToken)
    {
        Tasks.Add(task);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> UpdateTaskAsync(ScheduledTask task, CancellationToken cancellationToken)
    {
        var index = Tasks.FindIndex(t => t.Id == task.Id);
        if (index < 0)
        {
            return Task.FromResult<Result<Unit>>(Error.NotFound("schedule.not_found", "x"));
        }

        Tasks[index] = Tasks[index] with { Enabled = task.Enabled, NextRunUtc = task.NextRunUtc };
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> DeleteTaskAsync(Guid id, CancellationToken cancellationToken)
    {
        Tasks.RemoveAll(t => t.Id == id);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<Unit>> AddRunAsync(ScheduledRun run, CancellationToken cancellationToken)
    {
        Runs.Add(run);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<ScheduledRun>>> ListRunsAsync(Guid? taskId, ConnectionId? connectionId, int max, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<ScheduledRun>>.Success(Runs.AsEnumerable().Reverse().Take(max).ToArray()));

    public Task<Result<int>> PurgeRunsAsync(DateTimeOffset olderThanUtc, int maxEntries, CancellationToken cancellationToken) =>
        Task.FromResult(Result<int>.Success(0));
}
