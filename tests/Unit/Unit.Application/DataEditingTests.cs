using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.Application.DataEditing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Editing rows of a table with an explicit save (RF-MDA-031, RF-MDA-014, RN-MDA-010, ADR-MDA-018).</summary>
public sealed class DataEditingTests
{
    private static readonly CapabilityDescriptor Edit = new(CapabilityKeys.DataEdit, CapabilityState.Complete);
    private static readonly CapabilityDescriptor Transactions = new(CapabilityKeys.Transactions, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;

    public DataEditingTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _connector.Objects =
        [
            Column("id", "INTEGER", key: true), Column("name", "VARCHAR(20)"), Column("price", "DECIMAL(10,2)"),
            Column("at", "TIMESTAMP"), Column("photo", "BLOB"),
        ];
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ApplyDataChangesUseCase UseCase() => new(
        _sessions, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits());

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private (Guid Id, FakeSession Session) Open(EnvironmentKind environment = EnvironmentKind.Test, bool readOnly = false, bool transactions = true)
    {
        _sessions.Environment = environment;
        var handle = _sessions.Add(_connector, readOnly, transactions ? [Edit, Transactions] : [Edit]);
        return (handle.Session.Descriptor.SessionId.Value, (FakeSession)handle.Session);
    }

    private static RowChangeDto Update(long id, string name) =>
        new(RowChangeKind.Update, [id], [new CellEditDto("name", name)]);

    private static ApplyDataChangesRequest Request(Guid session, string? token = null, params RowChangeDto[] changes) =>
        new(session, "table/main/t", changes, token);

    [Fact]
    public async Task Update_InTest_RunsInOneTransaction_AndIsAudited()
    {
        var (id, session) = Open();

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana"), Update(2, "Bia")), Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.True(result.Value.Applied);
        Assert.Equal(2, result.Value.ChangesApplied);
        Assert.Equal((1, 1, 0), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(["update name=Ana where 1", "update name=Bia where 2"], _connector.Commands.Select(c => c.Text));
        Assert.Equal(AuditOutcome.Succeeded, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ARowThatIsNotExactlyOne_UndoesTheWholeSet()
    {
        var (id, session) = Open();
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(
            new QueryExecutionResult([], ++calls == 2 ? 0 : 1, TimeSpan.Zero, null)));

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana"), Update(2, "Bia"), Update(3, "Cris")), Ct);

        Assert.False(result.Value.Applied);
        Assert.Equal("data.row_not_matched", result.Value.ErrorCode);
        Assert.Equal(1, result.Value.FailedChangeIndex);
        Assert.Equal(0, result.Value.ChangesApplied);
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
        Assert.Equal(2, _connector.Commands.Count);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task AServerError_UndoesTheWholeSet()
    {
        var (id, session) = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(Error.Validation("db.constraint", "Duplicate key.")));

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.False(result.Value.Applied);
        Assert.Equal("db.constraint", result.Value.ErrorCode);
        Assert.Equal(1, session.Rollbacks);
        Assert.Equal(0, session.Commits);
    }

    [Fact]
    public async Task Production_AsksFirst_ThenAppliesWithTheToken_ButNotWithAnotherSet()
    {
        var (id, _) = Open(EnvironmentKind.Production);
        var set = new[] { Update(1, "Ana") };

        var asked = await UseCase().ExecuteAsync(Request(id, null, set), Ct);
        Assert.Equal("query.confirmation_required", asked.Value.ErrorCode);
        var confirmation = asked.Value.Confirmation!;
        Assert.True(confirmation.Production);
        Assert.False(confirmation.Destructive);
        Assert.Equal("main.t", confirmation.Target);
        Assert.Empty(_connector.Commands);
        Assert.Empty(_audit.Items);

        var other = await UseCase().ExecuteAsync(Request(id, confirmation.Token, Update(1, "Other")), Ct);
        Assert.NotNull(other.Value.Confirmation);
        Assert.Empty(_connector.Commands);

        var asked2 = await UseCase().ExecuteAsync(Request(id, null, set), Ct);
        var applied = await UseCase().ExecuteAsync(Request(id, asked2.Value.Confirmation!.Token, set), Ct);
        Assert.True(applied.Value.Applied);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal("data.edit", audited.Operation);
        Assert.Contains("\"confirmed\":true", audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADelete_AsksEvenInTest_AndIsMarkedDestructive()
    {
        var (id, _) = Open();

        var asked = await UseCase().ExecuteAsync(Request(id, null, new RowChangeDto(RowChangeKind.Delete, [5L], [])), Ct);

        Assert.True(asked.Value.Confirmation!.Destructive);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task ReadOnlySession_BlocksAndAuditsWithoutRunningAnything()
    {
        var (id, session) = Open(readOnly: true);

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task WithoutTransactions_AlwaysAsks_AndKeepsWhatAlreadyRanOnFailure()
    {
        var (id, session) = Open(transactions: false);
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(
            new QueryExecutionResult([], ++calls == 2 ? 0 : 1, TimeSpan.Zero, null)));
        var set = new[] { Update(1, "Ana"), Update(2, "Bia") };

        var asked = await UseCase().ExecuteAsync(Request(id, null, set), Ct);
        Assert.NotNull(asked.Value.Confirmation);
        Assert.False(asked.Value.TransactionUsed);

        var result = await UseCase().ExecuteAsync(Request(id, asked.Value.Confirmation!.Token, set), Ct);

        Assert.False(result.Value.Applied);
        Assert.False(result.Value.TransactionUsed);
        Assert.Equal(1, result.Value.ChangesApplied);
        Assert.Equal(1, result.Value.FailedChangeIndex);
        Assert.Equal((0, 0, 0), (session.Begins, session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task TableWithoutAPrimaryKey_CannotBeEdited()
    {
        _connector.Objects = [Column("name", "VARCHAR(20)")];
        var (id, _) = Open();

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.Equal("edit.no_key", result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Theory]
    [InlineData("photo", "x", "edit.binary_invalid")]
    [InlineData("price", "12,5x", "edit.value_invalid")]
    [InlineData("nope", "x", "edit.column_unknown")]
    public async Task ABadCell_IsRefusedBeforeAnythingRuns(string column, string text, string code)
    {
        var (id, session) = Open();

        var result = await UseCase().ExecuteAsync(
            Request(id, null, new RowChangeDto(RowChangeKind.Update, [1L], [new CellEditDto(column, text)])), Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
    }

    [Fact]
    public async Task Values_AreConvertedWithTheInvariantCulture_AndNullIsExplicit()
    {
        var (id, _) = Open();

        var result = await UseCase().ExecuteAsync(
            Request(id, null, new RowChangeDto(RowChangeKind.Insert, null,
                [new CellEditDto("id", "7"), new CellEditDto("price", "1234.50"), new CellEditDto("name", null), new CellEditDto("at", "2026-12-20T08:30:00-03:00")])), Ct);

        Assert.True(result.Value.Applied);
        Assert.Equal("insert id=7,price=1234.50,name=,at=12/20/2026 08:30:00 -03:00", _connector.Commands[0].Text);
    }

    [Fact]
    public async Task AFailingAuditTrail_DoesNotChangeTheResult()
    {
        var (id, _) = Open();
        _audit.FailAddWith = Error.Validation("audit.broken", "Disk full.");

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.True(result.Value.Applied);
    }

    [Fact]
    public void TheHash_IsStable_AndDependsOnEverythingThatMatters()
    {
        var a = ApplyDataChangesUseCase.HashOf(Request(Guid.Empty, null, Update(1, "Ana")));

        Assert.Equal(a, ApplyDataChangesUseCase.HashOf(Request(Guid.NewGuid(), "token", Update(1, "Ana"))));
        Assert.NotEqual(a, ApplyDataChangesUseCase.HashOf(Request(Guid.Empty, null, Update(1, "Ana "))));
        Assert.NotEqual(a, ApplyDataChangesUseCase.HashOf(Request(Guid.Empty, null, Update(2, "Ana"))));

        static string OfKey(object key) => ApplyDataChangesUseCase.HashOf(Request(Guid.Empty, null, new RowChangeDto(RowChangeKind.Delete, [key], [])));
        Assert.NotEqual(OfKey(new byte[] { 1 }), OfKey(new byte[] { 2 }));
        Assert.NotEqual(OfKey(new DateTime(2026, 1, 1)), OfKey(new DateTime(2026, 1, 1).AddTicks(1)));
        Assert.NotEqual(a, ApplyDataChangesUseCase.HashOf(Request(Guid.Empty, null, new RowChangeDto(RowChangeKind.Update, [1L], [new CellEditDto("name", null)]))));
    }
}
