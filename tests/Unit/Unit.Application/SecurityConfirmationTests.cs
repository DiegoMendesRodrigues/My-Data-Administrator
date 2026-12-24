using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Confirmation of risky commands and the audit trail (RF-MDA-014, CA-MDA-007, ADR-MDA-015, ADR-MDA-016).</summary>
public sealed class SecurityConfirmationTests
{
    private static readonly CapabilityDescriptor CanExecute = new(CapabilityKeys.QueryExecute, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryQueryHistoryRepository _history = new();
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;

    public SecurityConfirmationTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ExecuteQueryUseCase UseCase() =>
        QueryUseCaseFactory.Create(
            _sessions, SqlEngine.Classifier, new QueryExecutionLimits(), _time,
            new QueryHistoryRecorder(_history, new QueryHistorySettingsStore(_preferences), SqlEngine.Detector, new QueryHistoryInsertCounter(), _time,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<QueryHistoryRecorder>.Instance),
            _security, _audit, _preferences);

    private Guid Open(EnvironmentKind environment, bool readOnly = false)
    {
        _sessions.Environment = environment;
        return _sessions.Add(_connector, readOnly, CanExecute).Session.Descriptor.SessionId.Value;
    }

    private static QueryExecutionRequest Request(Guid session, string sql, string? token = null) =>
        new(session, sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>(), token);

    [Fact]
    public async Task Fields_TravelApart_AnotherValueAsksAgain_AndHistoryKeepsOnlyTheNames()
    {
        const string Typed = "update ${tabela} set a = 1 where id = :id";
        _sessions.Environment = EnvironmentKind.Production;
        var session = _sessions.Add(new FakeConnector("sqlite"), readOnly: false, CanExecute).Session.Descriptor.SessionId.Value;
        QueryExecutionRequest With(long id, string? token = null) => new(
            session, Typed, QueryExecutionMode.Script, null, new Dictionary<string, object?> { ["id"] = id }, token,
            Variables: new Dictionary<string, string> { ["tabela"] = "clientes_secretos" });

        var asked = await UseCase().ExecuteAsync(With(4242), null, Ct);
        var token = asked.Value.Confirmation!.Token;
        var other = await UseCase().ExecuteAsync(With(9999, token), null, Ct);

        Assert.Equal("query.confirmation_required", other.Value.ErrorCode);
        var confirmed = await UseCase().ExecuteAsync(With(9999, other.Value.Confirmation!.Token), null, Ct);
        Assert.True(confirmed.Value.Succeeded, confirmed.Value.ErrorMessage);
        Assert.Equal(Typed, Assert.Single(_history.Items).SqlText);
    }

    [Fact]
    public async Task ProductionWrite_AsksFirst_AndNothingRunsOrIsRecorded()
    {
        var session = Open(EnvironmentKind.Production);

        var result = await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct);

        var summary = result.Value;
        Assert.False(summary.Succeeded);
        Assert.Equal("query.confirmation_required", summary.ErrorCode);
        var confirmation = Assert.IsType<ConfirmationRequestDto>(summary.Confirmation);
        Assert.True(confirmation.Production);
        Assert.False(confirmation.Destructive);
        Assert.Equal("Write", confirmation.Intent);
        Assert.Empty(_history.Items);
        Assert.Empty(_audit.Items);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task ConfirmedWrite_RunsOnce_AndIsAuditedWithoutItsText()
    {
        var session = Open(EnvironmentKind.Production);
        var asked = (await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct)).Value.Confirmation!;

        var result = await UseCase().ExecuteAsync(Request(session, "insert into t values (1)", asked.Token), null, Ct);

        Assert.True(result.Value.Succeeded);
        var entry = Assert.Single(_audit.Items);
        Assert.Equal(AuditOutcome.Succeeded, entry.Outcome);
        Assert.Equal("query.execute", entry.Operation);
        Assert.NotNull(entry.ConnectionId);
        Assert.NotNull(entry.DetailsJson);
        using var details = JsonDocument.Parse(entry.DetailsJson!);
        Assert.True(details.RootElement.GetProperty("confirmed").GetBoolean());
        Assert.Equal("Production", details.RootElement.GetProperty("environment").GetString());
        Assert.Equal("Write", details.RootElement.GetProperty("intent").GetString());
        Assert.Equal(64, details.RootElement.GetProperty("sqlHash").GetString()!.Length);
        Assert.DoesNotContain("insert", entry.DetailsJson!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("values", entry.DetailsJson!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Token_IsSingleUse_AndBoundToTheExactText()
    {
        var session = Open(EnvironmentKind.Production);
        var asked = (await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct)).Value.Confirmation!;

        var other = await UseCase().ExecuteAsync(Request(session, "insert into t values (2)", asked.Token), null, Ct);
        Assert.Equal("query.confirmation_required", other.Value.ErrorCode);

        var again = await UseCase().ExecuteAsync(Request(session, "insert into t values (1)", asked.Token), null, Ct);
        Assert.Equal("query.confirmation_required", again.Value.ErrorCode);
        Assert.Empty(_audit.Items);
    }

    [Fact]
    public async Task ExpiredToken_AsksAgain()
    {
        var session = Open(EnvironmentKind.Production);
        var asked = (await UseCase().ExecuteAsync(Request(session, "update t set a = 1 where b = 2"), null, Ct)).Value.Confirmation!;
        _time.Advance(TimeSpan.FromMinutes(3));

        var result = await UseCase().ExecuteAsync(Request(session, "update t set a = 1 where b = 2", asked.Token), null, Ct);

        Assert.Equal("query.confirmation_required", result.Value.ErrorCode);
    }

    [Fact]
    public async Task ProductionDestructive_AsksOnceWithTheTarget_AndRunsAfterConfirming()
    {
        var session = Open(EnvironmentKind.Production);
        var asked = (await UseCase().ExecuteAsync(Request(session, "drop table orders"), null, Ct)).Value.Confirmation!;
        Assert.True(asked.Destructive);
        Assert.True(asked.Production);
        Assert.Equal("ORDERS", asked.Target);

        var done = await UseCase().ExecuteAsync(Request(session, "drop table orders", asked.Token), null, Ct);

        Assert.True(done.Value.Succeeded);
        Assert.Equal("ORDERS", Assert.Single(_audit.Items).Target);
    }

    [Fact]
    public async Task DestructiveWithoutAKnownTarget_StillAsksOnce()
    {
        var session = Open(EnvironmentKind.Production);

        var asked = (await UseCase().ExecuteAsync(Request(session, "drop table \"My Orders\""), null, Ct)).Value.Confirmation!;

        Assert.Null(asked.Target);
        Assert.True(asked.Destructive);
    }

    [Fact]
    public async Task DestructiveOutsideProduction_Asks()
    {
        var session = Open(EnvironmentKind.Development);
        var asked = (await UseCase().ExecuteAsync(Request(session, "delete from t"), null, Ct)).Value.Confirmation!;
        Assert.False(asked.Production);

        var done = await UseCase().ExecuteAsync(Request(session, "delete from t", asked.Token), null, Ct);

        Assert.True(done.Value.Succeeded);
    }

    [Fact]
    public async Task OrdinaryWriteOutsideProduction_RunsAtOnce_AndStillIsAudited()
    {
        var session = Open(EnvironmentKind.Test);

        var result = await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct);

        Assert.True(result.Value.Succeeded);
        var entry = Assert.Single(_audit.Items);
        using var details = JsonDocument.Parse(entry.DetailsJson!);
        Assert.False(details.RootElement.GetProperty("confirmed").GetBoolean());
    }

    [Fact]
    public async Task Reads_AreNeverAskedAboutNorAudited()
    {
        var session = Open(EnvironmentKind.Production);

        var result = await UseCase().ExecuteAsync(Request(session, "select 1"), null, Ct);

        Assert.True(result.Value.Succeeded);
        Assert.Empty(_audit.Items);
    }

    [Fact]
    public async Task ReadOnlyConnection_BlocksAndAuditsTheAttempt()
    {
        var session = Open(EnvironmentKind.Production, readOnly: true);

        var result = await UseCase().ExecuteAsync(Request(session, "delete from t"), null, Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        var entry = Assert.Single(_audit.Items);
        Assert.Equal(AuditOutcome.Blocked, entry.Outcome);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task FailedStatement_IsAuditedAsFailed()
    {
        _connector.OnExecute = (_, _) => Task.FromResult(MyDataAdministrator.BuildingBlocks.Result<QueryExecutionResult>.Failure(
            new MyDataAdministrator.BuildingBlocks.Error("db.syntax", "bad", MyDataAdministrator.BuildingBlocks.ErrorCategory.Validation)));
        var session = Open(EnvironmentKind.Test);

        await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct);

        var entry = Assert.Single(_audit.Items);
        Assert.Equal(AuditOutcome.Failed, entry.Outcome);
        Assert.Contains("db.syntax", entry.DetailsJson!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditFailure_NeverChangesTheResult()
    {
        _audit.FailAddWith = new MyDataAdministrator.BuildingBlocks.Error("storage.write_failed", "x", MyDataAdministrator.BuildingBlocks.ErrorCategory.LocalStorage);
        var session = Open(EnvironmentKind.Test);

        var result = await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct);

        Assert.True(result.Value.Succeeded);
    }

    [Fact]
    public async Task AuditOff_RecordsNothing()
    {
        _preferences.Values[AuditSettingsStore.EnabledKey] = "false";
        var session = Open(EnvironmentKind.Test);

        await UseCase().ExecuteAsync(Request(session, "insert into t values (1)"), null, Ct);

        Assert.Empty(_audit.Items);
    }

    [Fact]
    public async Task Retention_RemovesOldEventsAndKeepsTheNewestOnes()
    {
        var recorder = new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AuditRecorder>.Instance);
        var useCases = new AuditUseCases(new AuditSettingsStore(_preferences), recorder, _audit);
        _audit.Items.Add(new AuditEvent(Guid.NewGuid(), null, "query.execute", null, AuditOutcome.Succeeded, _time.GetUtcNow().AddDays(-181), Guid.NewGuid(), null));
        _audit.Items.Add(new AuditEvent(Guid.NewGuid(), null, "query.execute", null, AuditOutcome.Succeeded, _time.GetUtcNow().AddDays(-1), Guid.NewGuid(), null));

        var purged = await useCases.PurgeAsync(Ct);

        Assert.Equal(1, purged.Value);
        Assert.Single(_audit.Items);
    }
}
