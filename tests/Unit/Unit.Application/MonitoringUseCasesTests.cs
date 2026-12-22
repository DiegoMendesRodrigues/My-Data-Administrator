using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Sessions, locks and ending a session (RF-MDA-050, ADR-MDA-042).</summary>
public sealed class MonitoringUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;

    public MonitoringUseCasesTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Monitoring = new FakeMonitoring();
        _connector.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Answer(command)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static QueryExecutionResult Answer(DatabaseCommand command)
    {
        if (command.Text == "sessions")
        {
            return Set(
                ["session_id", "user_name", "database_name", "client_host", "state", "duration_seconds", "wait_event", "query_text", "is_current"],
                ["7", "me", "db", "10.0.0.1", "active", 3L, "", "select 1", 1],
                ["8", "other", "db", "10.0.0.2", "idle", 120, "Lock:relation", "update t set a = 1", 0]);
        }

        if (command.Text == "locks")
        {
            return Set(["blocked_id", "blocking_id", "wait_seconds", "lock_mode", "object_name", "blocked_query"], ["8", "9", 5L, "Lock", "t", "update t set a = 1"]);
        }

        return new QueryExecutionResult([], 0, TimeSpan.Zero, null);
    }

    private static QueryExecutionResult Set(string[] columns, params object?[][] rows) => new(
        [new QueryResultSet(columns.Select(c => new ColumnDefinition(c, "text", typeof(object), true)).ToArray(), ToAsync(rows))], null, TimeSpan.Zero, null);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> ToAsync(object?[][] rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    private MonitoringUseCases UseCases() => new(
        _sessions, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits(), _time);

    private Guid Open(bool readOnly = false, EnvironmentKind environment = EnvironmentKind.Test)
    {
        _sessions.Environment = environment;
        return _sessions.Add(_connector, readOnly).Session.Descriptor.SessionId.Value;
    }

    [Fact]
    public async Task ListSessions_MapsRows_AndSaysWhereAndHowItWasRead()
    {
        var result = await UseCases().ListSessionsAsync(Open(), Ct);

        var snapshot = result.Value;
        Assert.Equal("server", snapshot.Origin);
        Assert.Equal(MonitorGranularity.Instantaneous, snapshot.Granularity);
        Assert.Equal(_time.GetUtcNow(), snapshot.CollectedAtUtc);
        Assert.Equal(2, snapshot.Sessions.Count);
        Assert.True(snapshot.Sessions[0].IsCurrent);
        Assert.Null(snapshot.Sessions[0].WaitEvent);
        Assert.Equal(120, snapshot.Sessions[1].DurationSeconds);
        Assert.Equal("Lock:relation", snapshot.Sessions[1].WaitEvent);
    }

    [Fact]
    public async Task ListLocks_MapsRows()
    {
        var result = await UseCases().ListLocksAsync(Open(), Ct);

        var wait = Assert.Single(result.Value.Locks);
        Assert.Equal(("8", "9", 5L), (wait.BlockedId, wait.BlockingId, wait.WaitSeconds));
    }

    [Fact]
    public async Task AConnectorWithoutViews_IsUnsupported()
    {
        _connector.Monitoring = null;

        var result = await UseCases().ListSessionsAsync(Open(), Ct);

        Assert.Equal("monitor.unsupported", result.Error!.Code);
    }

    [Fact]
    public async Task Kill_AsksFirst_ThenRunsOnceWithTheToken_AndAuditsWithoutText()
    {
        var session = Open();
        var asked = await UseCases().KillSessionAsync(new KillSessionRequest(session, "8", null), Ct);
        Assert.NotNull(asked.Value.Confirmation);
        Assert.DoesNotContain(_connector.Commands, c => c.Text.StartsWith("kill", StringComparison.Ordinal));

        var done = await UseCases().KillSessionAsync(new KillSessionRequest(session, "8", asked.Value.Confirmation!.Token), Ct);

        Assert.True(done.Value.Done);
        Assert.Single(_connector.Commands, c => c.Text == "kill 8");
        var audited = Assert.Single(_audit.Items);
        Assert.Equal(("monitor.kill_session", AuditOutcome.Succeeded), (audited.Operation, audited.Outcome));
        Assert.DoesNotContain("kill", audited.DetailsJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Kill_RefusesTheSessionThatLooks()
    {
        var result = await UseCases().KillSessionAsync(new KillSessionRequest(Open(), "7", null), Ct);

        Assert.Equal("monitor.own_session", result.Error!.Code);
        Assert.DoesNotContain(_connector.Commands, c => c.Text.StartsWith("kill", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Kill_IsBlockedAndAuditedOnAReadOnlyProfile()
    {
        var result = await UseCases().KillSessionAsync(new KillSessionRequest(Open(readOnly: true), "8", null), Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Kill_RejectsAnIdThatIsNotANumber()
    {
        var result = await UseCases().KillSessionAsync(new KillSessionRequest(Open(), "8; drop", null), Ct);

        Assert.Equal("monitor.session_id_invalid", result.Error!.Code);
    }

    private sealed class FakeMonitoring : IMonitoringProvider
    {
        public string Origin => "server";

        public DatabaseCommand BuildSessionsCommand() => new("sessions", new Dictionary<string, object?>(), null, true);

        public DatabaseCommand BuildLocksCommand() => new("locks", new Dictionary<string, object?>(), null, true);

        public DatabaseCommand BuildMetricsCommand() => new("metrics", new Dictionary<string, object?>(), null, true);

        public Result<DatabaseCommand> BuildKillCommand(string targetSessionId) =>
            targetSessionId.All(char.IsAsciiDigit)
                ? new DatabaseCommand("kill " + targetSessionId, new Dictionary<string, object?>(), null, false)
                : Error.Validation("monitor.session_id_invalid", "bad id");
    }
}
