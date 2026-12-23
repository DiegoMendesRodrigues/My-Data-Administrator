using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Migration;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Preview and run of a schema synchronization: confirmation tied to the script, transaction, partial failure, read-only block, audit and history (RF-MDA-043, ADR-MDA-026).</summary>
public sealed class SyncSchemaTests
{
    private static readonly CapabilityDescriptor Sync = new(CapabilityKeys.SchemaSync, CapabilityState.Complete);
    private static readonly CapabilityDescriptor Transactional = new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakePlanner _planner = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly InMemoryMigrationHistory _history = new();
    private readonly IServiceProvider _security;
    private int _runs;

    public SyncSchemaTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        _connector.OnSchemaScript = (change, _) =>
            new SchemaScript([new SchemaScriptStatement(change.GetType().Name + " " + change.Table.Name, change.Table.Name, change is DropTableChange)], []);
        _planner.Comparison = new SchemaComparison([], new SchemaChangePlan([new CreateTableChange(Table("a")), new DropTableChange(Table("b"))], []));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SchemaTable Table(string name) => new(null, name, [], null, [], [], [], []);

    private static SchemaSnapshot Desired() => new("fake", null, "db", [Table("a")], []);

    private PreviewSyncUseCase Preview() => new(
        _sessions, _planner, SqlEngine.Classifier, SqlEngine.Splitter, SqlEngine.Dialects, SqlEngine.RiskAnalyzer, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>());

    private ExecuteSyncUseCase Execute() => new(
        _sessions, _planner, SqlEngine.Classifier, SqlEngine.Splitter, SqlEngine.Dialects, SqlEngine.RiskAnalyzer, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new MigrationRecorder(_history, _time, NullLogger<MigrationRecorder>.Instance),
        _time,
        new QueryExecutionLimits());

    private FakeSession Open(bool transactional = true, bool readOnly = false, EnvironmentKind environment = EnvironmentKind.Test)
    {
        _sessions.Environment = environment;
        var handle = _sessions.Add(_connector, readOnly, transactional ? [Sync, Transactional] : [Sync]);
        Session = handle.Session.Descriptor.SessionId.Value;
        return (FakeSession)handle.Session;
    }

    private Guid Session { get; set; }

    private SyncRequest Request(string? token = null) => new(Session, Desired(), token);

    private async Task<string> TokenAsync() => (await Preview().ExecuteAsync(Request(), Ct)).Value.Confirmation!.Token;

    // A model file can carry any text as the type, default or check of a column of the same dialect.
    [Theory]
    [InlineData("CREATE TABLE a (x int); DROP TABLE customers; --)")]
    [InlineData("CREATE TABLE a (x int DEFAULT 'open)")]
    public async Task AStepThatIsNotOneStatement_NeverRuns(string text)
    {
        Open();
        _connector.OnSchemaScript = (change, _) => new SchemaScript([new SchemaScriptStatement(text, change.Table.Name, false)], []);

        Assert.Equal("sync.script_inconsistent", (await Preview().ExecuteAsync(Request(), Ct)).Error!.Code);
        Assert.Equal("sync.script_inconsistent", (await Execute().ExecuteAsync(Request(), Ct)).Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Preview_ShowsTheScriptAndTheRisk_AndRunsNothing()
    {
        Open(environment: EnvironmentKind.Production);

        var preview = (await Preview().ExecuteAsync(Request(), Ct)).Value;

        Assert.Equal(["CreateTableChange a", "DropTableChange b"], preview.Plan.Script.Statements.Select(s => s.Text));
        Assert.True(preview.Destructive);
        Assert.True(preview.Production);
        Assert.True(preview.Transactional);
        Assert.Null(preview.Blocked);
        Assert.NotNull(preview.Confirmation);
        Assert.Empty(_connector.Commands);
        Assert.Empty(_audit.Items);
        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task Preview_OnAReadOnlyConnection_IsBlocked_WithoutAToken()
    {
        Open(readOnly: true);

        var preview = (await Preview().ExecuteAsync(Request(), Ct)).Value;

        Assert.Equal("sync.read_only", preview.Blocked);
        Assert.Null(preview.Confirmation);
    }

    [Fact]
    public async Task AStepTheDialectCannotDo_BlocksThePreview_AndTheRun()
    {
        Open();
        _connector.OnSchemaScript = (change, _) => new SchemaScript([], [new("ddl.alter_column_unsupported", "a.c", "cannot", true)]);

        var preview = (await Preview().ExecuteAsync(Request(), Ct)).Value;
        var run = await Execute().ExecuteAsync(Request("whatever"), Ct);

        Assert.Equal("sync.incompatible", preview.Blocked);
        Assert.Contains(preview.Plan.Differences, d => d.Class == SchemaDifferenceClass.Incompatibility);
        Assert.Equal("sync.incompatible", run.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task Execute_WithoutTheToken_AsksForConfirmation_EvenInDevelopment_AndRunsNothing()
    {
        var session = Open(environment: EnvironmentKind.Development);

        var result = (await Execute().ExecuteAsync(Request(), Ct)).Value;

        Assert.Equal(SyncStatus.ConfirmationRequired, result.Status);
        Assert.True(result.Confirmation!.Destructive);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task Execute_WithTheToken_RunsOneStatementPerStepInOneTransaction_AndKeepsTheHistoryAndTheAudit()
    {
        var session = Open();
        var token = await TokenAsync();

        var result = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal((SyncStatus.Applied, 2, 2), (result.Status, result.StepsTotal, result.StepsApplied));
        Assert.Equal(["CreateTableChange a", "DropTableChange b"], _connector.Commands.Select(c => c.Text));
        Assert.Equal((1, 1, 0), (session.Begins, session.Commits, session.Rollbacks));
        var run = Assert.Single(_history.Items);
        Assert.Equal((MigrationStatus.Applied, 2, 2, true), (run.Status, run.StepsTotal, run.StepsApplied, run.Destructive));
        Assert.Matches("^[0-9A-F]{64}$", run.ScriptHash);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal(("schema.sync", AuditOutcome.Succeeded), (audited.Operation, audited.Outcome));
        Assert.DoesNotContain("DropTableChange", audited.DetailsJson, StringComparison.Ordinal);
        Assert.Contains(run.ScriptHash, audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTokenIsUsedOnce_AndIsTiedToTheScript()
    {
        Open();
        var token = await TokenAsync();
        _ = await Execute().ExecuteAsync(Request(token), Ct);
        _connector.Commands.Clear();

        var again = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal(SyncStatus.ConfirmationRequired, again.Status);
        Assert.Empty(_connector.Commands);

        // The database changed after the preview: the script is another, so the old token no longer serves.
        var old = await TokenAsync();
        _planner.Comparison = new SchemaComparison([], new SchemaChangePlan([new DropTableChange(Table("c"))], []));
        Assert.Equal(SyncStatus.ConfirmationRequired, (await Execute().ExecuteAsync(Request(old), Ct)).Value.Status);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task AFailureWithTransactionalDdl_UndoesEverything()
    {
        var session = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(++_runs == 2
            ? Result<QueryExecutionResult>.Failure(Error.Conflict("db.object_exists", "exists"))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        var token = await TokenAsync();

        var result = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal((SyncStatus.RolledBack, 0, 2, "db.object_exists"), (result.Status, result.StepsApplied, result.FailedStep, result.ErrorCode));
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(MigrationStatus.RolledBack, Assert.Single(_history.Items).Status);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task AFailureWithoutTransactionalDdl_StopsAndReportsWhatStays()
    {
        var session = Open(transactional: false);
        _connector.OnExecute = (_, _) => Task.FromResult(++_runs == 2
            ? Result<QueryExecutionResult>.Failure(Error.Conflict("db.object_exists", "exists"))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        _planner.Comparison = new SchemaComparison([], new SchemaChangePlan([new CreateTableChange(Table("a")), new CreateTableChange(Table("b")), new CreateTableChange(Table("c"))], []));
        var token = await TokenAsync();

        var result = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal((SyncStatus.PartiallyApplied, 1, 2, 3), (result.Status, result.StepsApplied, result.FailedStep, result.StepsTotal));
        Assert.Equal(2, _connector.Commands.Count);
        Assert.Equal((0, 0, 0), (session.Begins, session.Commits, session.Rollbacks));
        var run = Assert.Single(_history.Items);
        Assert.Equal((MigrationStatus.PartiallyApplied, 1), (run.Status, run.StepsApplied));
    }

    [Fact]
    public async Task AFailureOnTheFirstStepWithoutTransactionalDdl_ChangedNothing()
    {
        Open(transactional: false);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Conflict("db.object_exists", "exists")));
        var token = await TokenAsync();

        var result = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal((SyncStatus.Failed, 0, 1), (result.Status, result.StepsApplied, result.FailedStep));
        Assert.Equal(MigrationStatus.Failed, Assert.Single(_history.Items).Status);
    }

    [Fact]
    public async Task ReadOnly_BlocksTheRun_AndAuditsIt()
    {
        var session = Open(readOnly: true);

        var result = await Execute().ExecuteAsync(Request("any"), Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
        Assert.Empty(_history.Items);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal((AuditOutcome.Blocked, "schema.sync"), (audited.Outcome, audited.Operation));
    }

    [Fact]
    public async Task EquivalentStructures_HaveNothingToDo_AndLeaveNoTrace()
    {
        Open();
        _planner.Comparison = new SchemaComparison([], new SchemaChangePlan([], []));

        var result = (await Execute().ExecuteAsync(Request(), Ct)).Value;

        Assert.Equal(SyncStatus.NothingToDo, result.Status);
        Assert.Empty(_audit.Items);
        Assert.Empty(_history.Items);
    }

    [Fact]
    public async Task WithoutTheCapability_TheSyncIsUnsupported()
    {
        _sessions.Environment = EnvironmentKind.Test;
        Session = _sessions.Add(_connector, false).Session.Descriptor.SessionId.Value;

        var result = await Preview().ExecuteAsync(Request(), Ct);

        Assert.Equal(ErrorCategory.UnsupportedCapability, result.Error!.Category);
    }

    [Fact]
    public async Task TheHistory_ListsNewestFirst_AndNeverHasTheScript()
    {
        Open();
        _ = await Execute().ExecuteAsync(Request(await TokenAsync()), Ct);
        _time.Advance(TimeSpan.FromMinutes(1));
        _ = await Execute().ExecuteAsync(Request(await TokenAsync()), Ct);
        var useCases = new MigrationHistoryUseCases(_history, _time);

        var list = (await useCases.ListAsync(null, 10, Ct)).Value;

        Assert.Equal(2, list.Count);
        Assert.True(list[0].StartedAtUtc > list[1].StartedAtUtc);
        Assert.Equal(0, (await useCases.PurgeAsync(Ct)).Value);
    }

    [Theory]
    [InlineData(true, 0, 1)]
    [InlineData(false, 1, 0)]
    public async Task CancellingInTheMiddle_IsRecordedWithWhatStays(bool transactional, int applied, int rollbacks)
    {
        var session = Open(transactional);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _connector.OnExecute = (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        };
        var token = await TokenAsync();

        var result = await Execute().ExecuteAsync(Request(token), cts.Token);

        Assert.True(result.IsCancelled);
        Assert.Single(_connector.Commands);
        Assert.Equal((0, rollbacks), (session.Commits, session.Rollbacks));
        Assert.False(session.InTransaction);
        var run = Assert.Single(_history.Items);
        Assert.Equal((MigrationStatus.Cancelled, applied), (run.Status, run.StepsApplied));
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ACommitThatFails_IsReportedAsUndone()
    {
        var session = Open();
        session.FailCommitWith = Error.Conflict("db.serialization", "Retry.");
        var token = await TokenAsync();

        var result = (await Execute().ExecuteAsync(Request(token), Ct)).Value;

        Assert.Equal((SyncStatus.RolledBack, 0, "db.serialization"), (result.Status, result.StepsApplied, result.ErrorCode));
        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsNeitherAppliedNorUndone()
    {
        var session = Open();
        session.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);
        var token = await TokenAsync();

        var result = await Execute().ExecuteAsync(Request(token), Ct);

        Assert.Equal("transaction.commit_unknown", result.Error!.Code);
        var run = Assert.Single(_history.Items);
        Assert.Equal((MigrationStatus.Failed, "transaction.commit_unknown"), (run.Status, run.ErrorCode));
        Assert.False(session.InTransaction);
    }

    [Fact]
    public async Task AnUnexpectedDriverException_StillUndoesTheTransaction()
    {
        var session = Open();
        _connector.OnExecute = (_, _) => throw new InvalidCastException("driver");
        var token = await TokenAsync();

        await Assert.ThrowsAsync<InvalidCastException>(() => Execute().ExecuteAsync(Request(token), Ct));

        Assert.False(session.InTransaction);
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task AnExpiredToken_AsksAgain()
    {
        Open();
        var token = await TokenAsync();
        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(SyncStatus.ConfirmationRequired, (await Execute().ExecuteAsync(Request(token), Ct)).Value.Status);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task AGeneratedStepThatIsARead_NeverRuns()
    {
        Open();
        _connector.OnSchemaScript = (change, _) => new SchemaScript([new SchemaScriptStatement("SELECT 1", change.Table.Name, false)], []);

        Assert.Equal("sync.script_inconsistent", (await Execute().ExecuteAsync(Request("any"), Ct)).Error!.Code);
        Assert.Empty(_connector.Commands);
    }
}
