using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Transactions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Manual transaction control (ADR-MDA-089).</summary>
public sealed class ManualTransactionTests
{
    private static readonly CapabilityDescriptor CanExecute = new(CapabilityKeys.QueryExecute, CapabilityState.Complete);
    private static readonly CapabilityDescriptor Transactions = new(CapabilityKeys.Transactions, CapabilityState.Complete);
    private static readonly CapabilityDescriptor TransactionalDdl = new(CapabilityKeys.SchemaTransactionalDdl, CapabilityState.Complete);

    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly ServiceProvider _security;

    public ManualTransactionTests() => _security = QueryUseCaseFactory.NewSecurity(_time);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ExecuteQueryUseCase Execute() => QueryUseCaseFactory.Create(
        _sessions, SqlEngine.Classifier, new QueryExecutionLimits(), _time,
        new QueryHistoryRecorder(new InMemoryQueryHistoryRepository(), new QueryHistorySettingsStore(_preferences), SqlEngine.Detector,
            new QueryHistoryInsertCounter(), _time, NullLogger<QueryHistoryRecorder>.Instance),
        _security, _audit, _preferences);

    private SessionTransactionUseCases Control() => new(
        _sessions,
        new TransactionAudit(
            new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
            _security.GetRequiredService<IRiskEvaluator>(), SqlEngine.RiskAnalyzer));

    private (Guid Id, FakeSession Session) Open(string connector = "sqlite", bool readOnly = false, params CapabilityDescriptor[] extra)
    {
        _sessions.Environment = EnvironmentKind.Development;
        var handle = _sessions.Add(new FakeConnector(connector), readOnly, [CanExecute, Transactions, .. extra]);
        return (handle.Session.Descriptor.SessionId.Value, (FakeSession)handle.Session);
    }

    private async Task<QueryExecutionSummaryDto> Run(Guid session, string sql, string? token = null)
    {
        var result = await Execute().ExecuteAsync(
            new QueryExecutionRequest(session, sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>(), token), null, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public async Task TheFirstChange_OpensOneTransaction_ReadsDoNot()
    {
        var (id, session) = Open();
        Assert.True(Control().SetManual(id, true, null).IsSuccess);

        await Run(id, "select 1");
        Assert.Equal(0, session.Begins);

        await Run(id, "insert into t values (1); insert into t values (2)");

        Assert.Equal(1, session.Begins);
        var state = Control().Get(id).Value;
        Assert.Equal(2, state.Statements);
        Assert.Equal(_time.GetUtcNow(), state.OpenedAt);
    }

    [Fact]
    public async Task Commit_EndsTheTransaction_AndIsAuditedWithoutText()
    {
        var (id, session) = Open();
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values ('segredo')");

        var committed = await Control().CommitAsync(id, Ct);

        Assert.Null(committed.Value.OpenedAt);
        Assert.Equal(1, session.Commits);
        var entry = Assert.Single(_audit.Items, a => a.Operation == "transaction.commit");
        Assert.DoesNotContain("segredo", entry.DetailsJson, StringComparison.Ordinal);
        Assert.Equal("session.no_transaction", (await Control().CommitAsync(id, Ct)).Error!.Code);
    }

    [Theory]
    [InlineData("commit")]
    [InlineData("begin")]
    [InlineData("insert into t values (1); rollback")]
    public async Task TypedTransactionControl_IsRefused_AndNothingRuns(string sql)
    {
        var (id, session) = Open();
        Control().SetManual(id, true, null);

        var result = await Execute().ExecuteAsync(
            new QueryExecutionRequest(id, sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>()), null, Ct);

        Assert.Equal("session.transaction_control_refused", result.Error!.Code);
        Assert.Equal(0, session.Begins);
    }

    [Fact]
    public async Task WhileOpen_ModeCannotChange()
    {
        var (id, _) = Open();
        Control().SetManual(id, true, null);
        await Run(id, "delete from t where id = 1");

        Assert.Equal("session.transaction_open", Control().SetManual(id, false, null).Error!.Code);

        await Control().RollbackAsync(id, Ct);
        Assert.False(Control().SetManual(id, false, null).Value.Manual);
    }

    [Fact]
    public void ReadOnlyConnection_CannotStopCommitting()
    {
        var (id, _) = Open(readOnly: true);

        Assert.False(Control().SetManual(id, true, null).IsSuccess);
    }

    [Fact]
    public async Task TheServerEndingIt_IsReported_AndAudited()
    {
        var (id, session) = Open();
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values (1)");
        session.EndedByServer();

        var summary = await Run(id, "insert into t values (2)");

        Assert.False(summary.Succeeded);
        Assert.Equal("session.transaction_lost", summary.ErrorCode);
        Assert.Null(Control().Get(id).Value.OpenedAt);
        Assert.Single(_audit.Items, a => a.Operation == "transaction.lost");
    }

    [Fact]
    public async Task AfterTheServerEndedIt_TheNextChangeDoesNotRun()
    {
        var (id, session) = Open();
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values (1)");
        session.EndedByServer();
        var executor = (FakeConnector)Assert.Single(_sessions.Handles).Value.Connector;
        var before = executor.Commands.Count;

        var summary = await Run(id, "insert into t values (2); insert into t values (3)");

        Assert.Equal("session.transaction_lost", summary.ErrorCode);
        Assert.Equal(before, executor.Commands.Count);
        Assert.Equal(1, session.Begins);
    }

    [Fact]
    public async Task CancellationThatEndsIt_IsNoticed()
    {
        var (id, session) = Open();
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values (1)");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var executor = (FakeConnector)Assert.Single(_sessions.Handles).Value.Connector;
        executor.OnExecute = (_, _) =>
        {
            session.EndedByServer();
            cancel.Cancel();
            return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };

        var result = await Execute().ExecuteAsync(
            new QueryExecutionRequest(id, "update t set a = 1 where a = 2", QueryExecutionMode.Script, null, new Dictionary<string, object?>()),
            null, cancel.Token);

        Assert.True(result.IsCancelled);
        Assert.Null(Control().Get(id).Value.OpenedAt);
        Assert.Single(_audit.Items, a => a.Operation == "transaction.lost");
    }

    [Theory]
    [InlineData("insert into t values (1); create table x (a int)", true)]
    [InlineData("create table x (a int); insert into x values (1)", false)]
    public async Task ImplicitCommit_CountsWhatTheScriptItselfWrote(string sql, bool asked)
    {
        var (id, _) = Open("mysql");
        Control().SetManual(id, true, null);

        var summary = await Run(id, sql);

        Assert.Equal(asked, summary.Confirmation?.ImplicitCommit ?? false);
    }

    [Fact]
    public async Task SchemaChange_WithoutTransactionalDdl_IsConfirmed_AndEndsTheTransaction()
    {
        var (id, session) = Open("mysql");
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values (1)");

        var asked = await Run(id, "create table x (a int)");

        Assert.True(asked.Confirmation!.ImplicitCommit);
        await Run(id, "create table x (a int)", asked.Confirmation.Token);
        Assert.Equal(1, session.Commits);
        Assert.Null(Control().Get(id).Value.OpenedAt);
    }

    [Fact]
    public async Task SchemaChange_WithTransactionalDdl_StaysInTheTransaction()
    {
        var (id, session) = Open("postgresql", extra: TransactionalDdl);
        Control().SetManual(id, true, null);
        await Run(id, "insert into t values (1)");

        await Run(id, "create table x (a int)");

        Assert.Equal(0, session.Commits);
        Assert.Equal(2, Control().Get(id).Value.Statements);
    }
}
