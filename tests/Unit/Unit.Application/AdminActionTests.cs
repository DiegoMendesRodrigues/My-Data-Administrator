using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Admin;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Administrative actions: preview, confirmation tied to the script, audit and distinct errors (RF-MDA-014, RF-MDA-015, CA-MDA-007, ADR-MDA-020).</summary>
public sealed class AdminActionTests
{
    private static readonly CapabilityDescriptor Drop = new(CapabilityKeys.AdminTableDrop, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;

    public AdminActionTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PreviewAdminActionUseCase Preview() => new(
        _sessions, SqlEngine.Classifier, SqlEngine.RiskAnalyzer, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>());

    private ExecuteAdminActionUseCase Execute() => new(
        _sessions, SqlEngine.Classifier, SqlEngine.RiskAnalyzer, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits());

    private Guid Open(EnvironmentKind environment = EnvironmentKind.Test, bool readOnly = false, params CapabilityDescriptor[] capabilities)
    {
        _sessions.Environment = environment;
        return _sessions.Add(_connector, readOnly, capabilities.Length == 0 ? [Drop] : capabilities).Session.Descriptor.SessionId.Value;
    }

    private static AdminActionRequest Request(Guid session, string? token = null) =>
        new(session, AdminActionKind.DropTable, "table/main/t", ConfirmationToken: token);

    [Fact]
    public async Task Preview_ShowsTheExactScriptAndTheTarget_AndRunsNothing()
    {
        var session = Open(EnvironmentKind.Production);

        var result = await Preview().ExecuteAsync(Request(session), Ct);

        var preview = result.Value;
        Assert.Equal("DROP TABLE \"main\".\"t\"", preview.Script);
        Assert.Equal("main.t", preview.Target);
        Assert.True(preview.Destructive);
        Assert.True(preview.Production);
        Assert.False(preview.Blocked);
        Assert.NotNull(preview.Confirmation);
        Assert.Empty(_connector.Commands);
        Assert.Empty(_audit.Items);
    }

    [Fact]
    public async Task ReadOnly_BlocksThePreview_AndTheExecutionIsAudited()
    {
        var session = Open(readOnly: true);

        var preview = await Preview().ExecuteAsync(Request(session), Ct);
        Assert.True(preview.Value.Blocked);
        Assert.Null(preview.Value.Confirmation);

        var run = await Execute().ExecuteAsync(Request(session), Ct);
        Assert.Equal("query.read_only_violation", run.Error!.Code);
        Assert.Empty(_connector.Commands);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal((AuditOutcome.Blocked, "admin.table.drop"), (audited.Outcome, audited.Operation));
    }

    [Fact]
    public async Task Execute_NeedsTheTokenOfThatScript_AndRunsItOnce()
    {
        var session = Open();
        var asked = await Execute().ExecuteAsync(Request(session), Ct);
        Assert.NotNull(asked.Value.Confirmation);
        Assert.Empty(_connector.Commands);

        var preview = await Preview().ExecuteAsync(Request(session), Ct);
        var done = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation!.Token), Ct);

        Assert.True(done.Value.Applied);
        Assert.Equal("DROP TABLE \"main\".\"t\"", Assert.Single(_connector.Commands).Text);
        var again = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation.Token), Ct);
        Assert.NotNull(again.Value.Confirmation);
        Assert.Single(_connector.Commands);
        Assert.Equal(AuditOutcome.Succeeded, Assert.Single(_audit.Items).Outcome);
        Assert.DoesNotContain("DROP", _audit.Items[0].DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATargetLookup_ThatFindsNothing_BuildsNoScript()
    {
        _connector.OnAdminLookup = _ => new DatabaseCommand("SELECT name", new Dictionary<string, object?>(), 30, true);
        var session = Open(capabilities: new CapabilityDescriptor(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete));

        var preview = await Preview().ExecuteAsync(new AdminActionRequest(session, AdminActionKind.DropObject, "function/s/f"), Ct);

        Assert.Equal("admin.target_not_found", preview.Error!.Code);
    }

    [Fact]
    public async Task ATargetLookup_ThatFindsTwoObjects_PicksNeither()
    {
        _connector.OnAdminLookup = _ => new DatabaseCommand("SELECT name", new Dictionary<string, object?>(), 30, true);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
            [QueryResultSet.FromRows([new ColumnDefinition("n", "text", typeof(string), null)], [["a"], ["b"]])], 0, TimeSpan.Zero, null)));
        var session = Open(capabilities: new CapabilityDescriptor(CapabilityKeys.AdminObjectDrop, CapabilityState.Complete));

        var preview = await Preview().ExecuteAsync(new AdminActionRequest(session, AdminActionKind.DropObject, "function/s/f"), Ct);

        Assert.Equal("admin.target_ambiguous", preview.Error!.Code);
    }

    [Fact]
    public async Task ATokenOfAnotherScript_IsNotAccepted()
    {
        var session = Open();
        var preview = await Preview().ExecuteAsync(Request(session), Ct);
        _connector.OnAdminBuild = _ => new AdminScript("DROP TABLE \"main\".\"other\"", true, "main.other", []);

        var run = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation!.Token), Ct);

        Assert.NotNull(run.Value.Confirmation);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task AScriptThatIsNotAChange_IsNeverRun()
    {
        var session = Open();
        _connector.OnAdminBuild = _ => new AdminScript("SELECT 1", false, "main.t", []);

        var preview = await Preview().ExecuteAsync(Request(session), Ct);

        Assert.Equal("admin.script_inconsistent", preview.Error!.Code);
    }

    [Fact]
    public async Task TheSqlEngineCanOnlyRaiseTheRisk()
    {
        var session = Open();
        _connector.OnAdminBuild = _ => new AdminScript("DROP TABLE \"main\".\"t\"", false, "main.t", []);

        var preview = await Preview().ExecuteAsync(Request(session), Ct);

        Assert.True(preview.Value.Destructive);
    }

    [Fact]
    public async Task AMissingCapability_IsReportedAsUnsupported()
    {
        var session = Open(capabilities: new CapabilityDescriptor(CapabilityKeys.AdminTableDrop, CapabilityState.Unsupported));

        var preview = await Preview().ExecuteAsync(Request(session), Ct);

        Assert.True(preview.IsFailure);
        Assert.Equal(ErrorCategory.UnsupportedCapability, preview.Error!.Category);
    }

    [Theory]
    [InlineData(ErrorCategory.Authorization, "permission")]
    [InlineData(ErrorCategory.Dependency, "dependency")]
    [InlineData(ErrorCategory.Constraint, "dependency")]
    [InlineData(ErrorCategory.Conflict, "exists")]
    [InlineData(ErrorCategory.NotFound, "not_found")]
    [InlineData(ErrorCategory.Provider, "other")]
    public async Task AServerFailure_KeepsItsKind_AndIsAudited(ErrorCategory category, string kind)
    {
        var session = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(new Error("db.x", "Refused.", category)));
        var preview = await Preview().ExecuteAsync(Request(session), Ct);

        var run = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation!.Token), Ct);

        Assert.False(run.Value.Applied);
        Assert.Equal(kind, run.Value.ErrorKind);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task AFailingAuditTrail_DoesNotChangeTheResult()
    {
        var session = Open();
        _audit.FailAddWith = Error.Validation("audit.broken", "Disk full.");
        var preview = await Preview().ExecuteAsync(Request(session), Ct);

        var run = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation!.Token), Ct);

        Assert.True(run.Value.Applied);
    }

    [Fact]
    public async Task CreateIndex_RefusesAColumnTheTableDoesNotHave()
    {
        var session = Open(capabilities: new CapabilityDescriptor(CapabilityKeys.AdminIndexCreate, CapabilityState.Complete));
        _connector.Objects = [new("column/main/t/a", "a", MyDataAdministrator.Domain.Databases.DatabaseObjectKind.Column, "table/main/t", null, "INTEGER", null, false, "INTEGER", new Dictionary<string, string?>())];

        var result = await Preview().ExecuteAsync(
            new AdminActionRequest(session, AdminActionKind.CreateIndex, "table/main/t", "ix", IndexColumns: ["nope"]), Ct);

        Assert.Equal("admin.columns_invalid", result.Error!.Code);
    }

    [Fact]
    public async Task CancellingTheAction_IsAuditedAsCancelled()
    {
        var session = Open();
        var preview = await Preview().ExecuteAsync(Request(session), Ct);
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Cancelled());

        var run = await Execute().ExecuteAsync(Request(session, preview.Value.Confirmation!.Token), Ct);

        Assert.True(run.IsCancelled);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }
}
