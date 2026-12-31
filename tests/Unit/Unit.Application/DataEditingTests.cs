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
    public async Task ABinaryFromAFile_IsBoundAsBytes_AndTooLargeIsRefused()
    {
        var (session, _) = Open();
        RowChangeDto Photo(int size) => new(RowChangeKind.Update, [1L], [new CellEditDto("photo", null) { Bytes = new byte[size] }]);

        var written = await UseCase().ExecuteAsync(Request(session, null, Photo(100_000)), Ct);
        var refused = await UseCase().ExecuteAsync(Request(session, null, Photo(EditLimits.MaxLobBytes + 1)), Ct);

        Assert.True(written.Value.Applied, written.Value.ErrorMessage);
        Assert.Equal("edit.value_too_large", refused.Error!.Code);
        Assert.NotEqual(
            ApplyDataChangesUseCase.HashOf(Request(session, null, Photo(1))),
            ApplyDataChangesUseCase.HashOf(Request(session, null, Photo(2))));
    }

    [Fact]
    public async Task AWholeValue_IsReadByTheKeyOfTheRow()
    {
        var (session, _) = Open();
        _connector.StreamColumns = [.. _connector.Objects.Select(o => new ColumnDefinition(o.Name, o.DataType!, typeof(object), null))];
        _connector.StreamRows = [[1L, new string('x', 2_000_000), 1m, null, null]];
        var reader = new MyDataAdministrator.Application.DataBrowsing.ReadCellValueUseCase(_sessions);

        var value = await reader.ExecuteAsync(session, "table/main/t", "name", [1L], Ct);
        var unknown = await reader.ExecuteAsync(session, "table/main/t", "name", [], Ct);

        Assert.Equal(2_000_000, Assert.IsType<string>(value.Value).Length);
        Assert.Equal(["id"], _connector.LastBrowseQuery!.Filters.Select(f => f.Column));
        Assert.Equal("edit.key_invalid", unknown.Error!.Code);
    }

    [Fact]
    public async Task AKeyChange_IsAlwaysConfirmed_AndNeverLeftEmpty()
    {
        var (session, _) = Open();

        var asked = await UseCase().ExecuteAsync(
            Request(session, null, new RowChangeDto(RowChangeKind.Update, [1L], [new CellEditDto("id", "2")])), Ct);
        var empty = await UseCase().ExecuteAsync(
            Request(session, null, new RowChangeDto(RowChangeKind.Update, [1L], [new CellEditDto("id", null)])), Ct);

        Assert.NotNull(asked.Value.Confirmation);
        Assert.Empty(_connector.Commands);
        Assert.Equal("edit.key_null", empty.Error!.Code);
    }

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

    // More than one is the dangerous case: a "key" that is not unique would change rows the user did not see.
    [Theory]
    [InlineData(0L)]
    [InlineData(2L)]
    [InlineData(null)]
    public async Task ARowThatIsNotExactlyOne_UndoesTheWholeSet(long? affected)
    {
        var (id, session) = Open();
        var calls = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(
            new QueryExecutionResult([], ++calls == 2 ? affected : 1, TimeSpan.Zero, null)));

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

    [Fact]
    public async Task AnUnexpectedDriverException_StillUndoesTheTransaction()
    {
        // A driver refuses some values with an exception of its own (InvalidCastException), which is not a Result.
        var (id, session) = Open();
        _connector.OnExecute = (_, _) => throw new InvalidCastException("driver");

        await Assert.ThrowsAsync<InvalidCastException>(() => UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct));

        Assert.False(session.InTransaction);
        Assert.Equal((1, 0, 1), (session.Begins, session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task ACommitThatFails_IsReportedAsNotApplied_AndLeavesNoTransactionOpen()
    {
        var (id, session) = Open();
        session.FailCommitWith = Error.Conflict("db.serialization", "Retry.");

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana"), Update(2, "Bia")), Ct);

        Assert.Equal((false, 0, "db.serialization"), (result.Value.Applied, result.Value.ChangesApplied, result.Value.ErrorCode));
        Assert.False(session.InTransaction);
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsReportedAsUnknown_NeverAsUndone()
    {
        var (id, session) = Open();
        session.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.Equal("transaction.commit_unknown", result.Error!.Code);
        Assert.False(session.InTransaction);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal(AuditOutcome.Failed, audited.Outcome);
        Assert.Contains("transaction.commit_unknown", audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellingDuringTheCommit_DoesNotHideThatItWasApplied()
    {
        var (id, session) = Open();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        session.OnCommit = cancellation.Cancel;

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), cancellation.Token);

        Assert.True(result.IsSuccess && result.Value.Applied);
        Assert.Equal((1, 0), (session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task WhenTheTransactionCannotBegin_NothingRuns()
    {
        var (id, session) = Open();
        session.FailBeginWith = Error.Conflict("db.transaction_open", "Open.");

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.Equal("db.transaction_open", result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellingOrClosingTheSession_InTheMiddle_UndoesEverything(bool closing)
    {
        var lifetime = _sessions.Lifetime = new FakeLifetime();
        var (id, session) = Open();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _connector.OnExecute = (_, _) =>
        {
            if (closing)
            {
                lifetime.Close();
            }
            else
            {
                cts.Cancel();
            }

            return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana"), Update(2, "Bia")), cts.Token);

        Assert.True(result.IsCancelled);
        Assert.Single(_connector.Commands);
        Assert.False(session.InTransaction);
        Assert.Equal((0, 1), (session.Commits, session.Rollbacks));
        Assert.Equal(0, lifetime.Active);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ApplyDataChangesUseCase.MaxChanges + 1)]
    public async Task ASetThatIsEmptyOrTooLarge_IsRefused(int count)
    {
        var (id, _) = Open();

        var result = await UseCase().ExecuteAsync(Request(id, null, [.. Enumerable.Range(1, count).Select(i => Update(i, "x"))]), Ct);

        Assert.Equal("edit.request_invalid", result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task AnUpdateOrADeleteWithoutTheKey_IsRefused()
    {
        var (id, _) = Open();

        var update = await UseCase().ExecuteAsync(Request(id, null, new RowChangeDto(RowChangeKind.Update, null, [new CellEditDto("name", "x")])), Ct);
        var delete = new RowChangeDto(RowChangeKind.Delete, null, []);
        var asked = await UseCase().ExecuteAsync(Request(id, null, delete), Ct);
        var confirmed = await UseCase().ExecuteAsync(Request(id, asked.Value.Confirmation!.Token, delete), Ct);

        Assert.Equal("edit.key_invalid", update.Error!.Code);
        Assert.Equal("edit.key_invalid", confirmed.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task ATokenOfAnotherSession_IsNotAccepted()
    {
        var (first, _) = Open(EnvironmentKind.Production);
        var (second, _) = Open(EnvironmentKind.Production);
        var asked = await UseCase().ExecuteAsync(Request(first, null, Update(1, "Ana")), Ct);

        var other = await UseCase().ExecuteAsync(Request(second, asked.Value.Confirmation!.Token, Update(1, "Ana")), Ct);

        Assert.NotNull(other.Value.Confirmation);
        Assert.Empty(_connector.Commands);
    }

    // An administrator (pg_cancel_backend) or statement_timeout: the driver says "cancelled" and nobody asked for it here.
    [Fact]
    public async Task ACommandCancelledByTheServer_IsACancelledResult_AndIsAudited()
    {
        var (id, session) = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Cancelled());

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.True(result.IsCancelled);
        Assert.False(session.InTransaction);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task WithTheTransactionOfTheUserOpen_NothingRuns()
    {
        var (id, session) = Open();
        _sessions.Handles.Values.Single().Transaction.Opened(DateTimeOffset.UnixEpoch);

        var result = await UseCase().ExecuteAsync(Request(id, null, Update(1, "Ana")), Ct);

        Assert.Equal("session.transaction_open", result.Error!.Code);
        Assert.Empty(_connector.Commands);
        Assert.Equal(0, session.Begins);
    }

    // The unit of the check is what the row had when it was read (ADR-MDA-094).
    [Fact]
    public async Task AnUpdateWithTheOriginalValues_ThatFindsNoRow_IsAConflict()
    {
        var (id, session) = Open();
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 0, TimeSpan.Zero, null)));
        var change = Update(1, "Ana") with { Originals = new Dictionary<string, object?> { ["name"] = "Before" } };

        var result = await UseCase().ExecuteAsync(Request(id, null, change), Ct);

        Assert.Equal(("edit.conflict", false, 0), (result.Value.ErrorCode, result.Value.Applied, result.Value.ChangesApplied));
        Assert.Equal((0, 1), (session.Commits, session.Rollbacks));
    }

    [Fact]
    public async Task ANumberWithMoreDigitsThanADecimal_IsRefused_NotRounded()
    {
        var (id, _) = Open();

        var result = await UseCase().ExecuteAsync(
            Request(id, null, new RowChangeDto(RowChangeKind.Update, [1L], [new CellEditDto("price", "12345678901234567890123456789.55")])), Ct);

        Assert.Equal("edit.value_invalid", result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }
}
