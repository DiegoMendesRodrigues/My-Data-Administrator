using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Engines.Migration;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Copying a table into a table of another connection: analysis first, batches, one transaction, no values in reports (RF-MDA-044, ADR-MDA-027).</summary>
public sealed class TransferTableTests
{
    private static readonly CapabilityDescriptor Transfer = new(CapabilityKeys.DataTransfer, CapabilityState.Complete);
    private static readonly CapabilityDescriptor Transactions = new(CapabilityKeys.Transactions, CapabilityState.Complete);

    private readonly FakeConnector _source = new("src");
    private readonly FakeConnector _target = new("dst");
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly IRowComparer _comparer;
    private readonly long _count = 3;
    private long _targetRows;

    public TransferTableTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _source.Objects = [Column("a", "INTEGER", key: true), Column("b", "VARCHAR(20)")];
        _target.Objects = [Column("A", "INTEGER", key: true), Column("B", "VARCHAR(20)"), Column("c", "VARCHAR(20)")];
        _source.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
            [new QueryResultSet([new ColumnDefinition("n", "bigint", typeof(long), false)], Rows([_count]))], null, TimeSpan.Zero, null)));
        _target.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
        _target.InsertBatchRows = 2;
        _target.CountRows = () => _targetRows;
        _comparer = new ServiceCollection().AddMdaMigration().BuildServiceProvider().GetRequiredService<IRowComparer>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(params object?[] first)
    {
        yield return first;
        await Task.CompletedTask;
    }

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private TransferTableUseCase UseCase() => new(
        _sessions, SqlEngine.Classifier, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits(), _comparer);

    private (TransferRequest Request, FakeSession Target) Open(bool readOnly = false, bool transactions = true, bool capability = true)
    {
        var source = _sessions.Add(_source, false, capability ? [Transfer] : []);
        var target = _sessions.Add(_target, readOnly, transactions ? [Transfer, Transactions] : [Transfer]);
        return (new TransferRequest(source.Session.Descriptor.SessionId.Value, "table/main/t", target.Session.Descriptor.SessionId.Value, "table/main/u"), (FakeSession)target.Session);
    }

    private async Task<TransferReportDto> ConfirmAndRunAsync(TransferRequest request)
    {
        var asked = await UseCase().ExecuteAsync(request, null, Ct);
        Assert.NotNull(asked.Value.Confirmation);
        return (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Value.Confirmation!.Token }, null, Ct)).Value;
    }

    [Fact]
    public async Task FirstCall_OnlyAnalyses_AndTheTokenThenCopiesInBatchesInOneTransaction()
    {
        var (request, target) = Open();
        _source.StreamRows = [[1, "x"], [2, "y"], [3, null]];

        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.False(asked.Applied);
        Assert.Equal(3, asked.Analysis.SourceRows);
        Assert.Equal([("a", "A"), ("b", "B")], asked.Analysis.Mapping.Select(m => (m.SourceColumn, m.TargetColumn)));
        Assert.Equal(["c"], asked.Analysis.UnmappedTargetColumns);
        Assert.Empty(asked.Analysis.UnmappedSourceColumns);
        Assert.True(asked.Analysis.Transactional);
        Assert.Empty(_target.Commands);
        Assert.Equal(0, target.Begins);
        Assert.Empty(_audit.Items);

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied);
        Assert.Equal((3, 3), (report.RowsRead, report.RowsInserted));
        Assert.Equal(["insert A=1,B=x;A=2,B=y", "insert A=3,B="], _target.Commands.Select(c => c.Text));
        Assert.Equal((1, 1, 0), (target.Begins, target.Commits, target.Rollbacks));
        var audited = Assert.Single(_audit.Items);
        Assert.Equal(("data.transfer", AuditOutcome.Succeeded), (audited.Operation, audited.Outcome));
        Assert.DoesNotContain("x", audited.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADatabaseErrorInTheMiddle_UndoesEverything_AndSaysWhereItFailed()
    {
        var (request, target) = Open();
        _source.StreamRows = [[1, "x"], [2, "y"], [3, "z"], [4, "w"]];
        var runs = 0;
        _target.OnExecute = (command, _) => Task.FromResult(++runs == 2
            ? Result<QueryExecutionResult>.Failure(Error.Conflict("db.duplicate_key", "duplicate"))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));

        var report = await ConfirmAndRunAsync(request);

        Assert.False(report.Applied);
        Assert.Equal(("db.duplicate_key", 3, 0), (report.ErrorCode, report.FailedRow, report.RowsInserted));
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task WithoutTransactions_TheRowsAlreadyWrittenStay_AndTheReportSaysSo()
    {
        var (request, target) = Open(transactions: false);
        _source.StreamRows = [[1, "x"], [2, "y"], [3, "z"]];
        var runs = 0;
        _target.OnExecute = (_, _) => Task.FromResult(++runs == 2
            ? Result<QueryExecutionResult>.Failure(Error.Conflict("db.duplicate_key", "duplicate"))
            : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));

        var report = await ConfirmAndRunAsync(request);

        Assert.False(report.Applied);
        Assert.Equal((false, 2L), (report.Transactional, report.RowsInserted));
        Assert.Equal((0, 0, 0), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task AValueThatDoesNotFit_StopsAndUndoesEverything_WithoutEchoingTheValue()
    {
        var (request, target) = Open();
        _source.StreamRows = [[1, "x"], ["not a number", "y"]];

        var report = await ConfirmAndRunAsync(request);

        Assert.False(report.Applied);
        Assert.Equal(("transfer.value_invalid", 2L, 0L), (report.ErrorCode, report.FailedRow, report.RowsInserted));
        Assert.DoesNotContain("not a number", report.Message, StringComparison.Ordinal);
        Assert.Empty(_target.Commands);
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task MaxRows_StopsTheRead()
    {
        var (request, _) = Open();
        _source.StreamRows = [[1, "x"], [2, "y"], [3, "z"]];

        var report = await ConfirmAndRunAsync(request with { MaxRows = 2 });

        Assert.True(report.Applied);
        Assert.Equal((2, 2), (report.RowsRead, report.RowsInserted));
    }

    [Fact]
    public async Task ATableIsNeverCopiedOntoItself_AlsoThroughAnotherSessionOfTheSameConnection()
    {
        var one = _sessions.Add(_target, false, [Transfer, Transactions]);
        var two = _sessions.AddFor(one.Context.ConnectionId, _target, false, [Transfer, Transactions]);
        var request = new TransferRequest(one.Session.Descriptor.SessionId.Value, "table/main/t", two.Session.Descriptor.SessionId.Value, "table/main/t");

        var result = await UseCase().ExecuteAsync(request, null, Ct);
        var sameSession = await UseCase().ExecuteAsync(request with { TargetSessionId = request.SourceSessionId }, null, Ct);

        Assert.Equal(("transfer.same_table", "transfer.same_session"), (result.Error?.Code, sameSession.Error?.Code));
        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task TooManyRowsToCheckTheirKeys_IsRefusedBeforeAnythingIsRead()
    {
        _targetRows = DataCompareLimits.MaxRows + 1;
        var (request, target) = Open();

        var report = (await UseCase().ExecuteAsync(request with { ExistingRows = TransferExistingRows.SkipExisting }, null, Ct)).Value;

        Assert.Equal(("transfer.target_too_large", null), (report.ErrorCode, report.Confirmation));
        Assert.Equal(0, target.Begins);
        Assert.DoesNotContain(_target.Commands, c => c.Text.StartsWith("insert", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheTokenIsTiedToTheRequest()
    {
        var (request, _) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var other = (await UseCase().ExecuteAsync(
            request with { ConfirmationToken = asked.Confirmation!.Token, Mapping = [new TransferColumnMapping("a", "A")] }, null, Ct)).Value;

        Assert.False(other.Applied);
        Assert.NotNull(other.Confirmation);
        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task ReadOnlyTarget_IsBlockedAndAudited()
    {
        var (request, target) = Open(readOnly: true);

        var result = await UseCase().ExecuteAsync(request, null, Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Equal(0, target.Begins);
        var audited = Assert.Single(_audit.Items);
        Assert.Equal((AuditOutcome.Blocked, "data.transfer"), (audited.Outcome, audited.Operation));
    }

    [Fact]
    public async Task SameSession_WithoutTheCapability_AndWithAnInvalidMapping_AreRefused()
    {
        var (request, _) = Open();

        Assert.Equal("transfer.same_session", (await UseCase().ExecuteAsync(request with { TargetSessionId = request.SourceSessionId }, null, Ct)).Error!.Code);
        Assert.Equal("transfer.mapping_invalid", (await UseCase().ExecuteAsync(request with { Mapping = [new TransferColumnMapping("a", "nope")] }, null, Ct)).Error!.Code);
        Assert.Equal("transfer.request_invalid", (await UseCase().ExecuteAsync(request with { BatchRows = 0 }, null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task WithoutTheCapability_ItIsUnsupported()
    {
        var (request, _) = Open(capability: false);

        var result = await UseCase().ExecuteAsync(request, null, Ct);

        Assert.Equal(ErrorCategory.UnsupportedCapability, result.Error!.Category);
    }

    [Fact]
    public async Task Cancelling_UndoesTheTransaction()
    {
        var (request, target) = Open();
        _source.StreamRows = [[1, "x"], [2, "y"], [3, "z"]];
        using var cts = new CancellationTokenSource();
        _target.OnExecute = (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));
        };
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, cts.Token);

        Assert.True(result.IsCancelled);
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ListTables_WalksTheTreeDownToTheTables()
    {
        var (request, _) = Open();
        _source.Objects =
        [
            new("schema/main", "main", DatabaseObjectKind.Schema, null, null, null, null, null, null, new Dictionary<string, string?>()),
            new("table/main/t", "t", DatabaseObjectKind.Table, "schema/main", "main", null, null, null, null, new Dictionary<string, string?>()),
        ];
        var useCase = new ListTablesUseCase(_sessions);

        var tables = (await useCase.ExecuteAsync(request.SourceSessionId, Ct)).Value;

        Assert.Contains(tables, t => t is { ObjectId: "table/main/t", Name: "t", Schema: "main" });
    }

    [Fact]
    public async Task ListTables_WithAConnectorThatIgnoresPages_ListsAFullLevelOnce()
    {
        var (request, _) = Open();
        _source.Objects = [.. Enumerable.Range(0, ListMetadataUseCase.MaxPageSize).Select(i => new DatabaseObject(
            "o" + i, "o" + i, i < 100 ? DatabaseObjectKind.Table : DatabaseObjectKind.View, null, "main", null, null, null, null, new Dictionary<string, string?>()))];

        var tables = (await new ListTablesUseCase(_sessions).ExecuteAsync(request.SourceSessionId, Ct)).Value;

        Assert.Equal(100, tables.Count);
    }

    [Fact]
    public async Task AnUnexpectedDriverException_StillUndoesTheTransactionOfTheTarget()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (_, _) => throw new InvalidCastException("driver");

        await Assert.ThrowsAsync<InvalidCastException>(
            () => UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct));

        Assert.False(target.InTransaction);
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task ASourceThatFailsInTheMiddle_UndoesEverything()
    {
        var (request, target) = Open();
        _target.InsertBatchRows = 1;
        _source.StreamFailure = new Error("db.lost", "Connection lost.", ErrorCategory.Network);
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.Equal("db.lost", result.Error!.Code);
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal(AuditOutcome.Failed, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task WithoutTransactions_ASourceThatFails_StillReportsTheRowsThatStay()
    {
        var (request, _) = Open(transactions: false);
        _target.InsertBatchRows = 1;
        _source.StreamFailure = new Error("db.lost", "Connection lost.", ErrorCategory.Network);

        var report = await ConfirmAndRunAsync(request);

        Assert.Equal((false, false, 1L, "db.lost"), (report.Applied, report.Transactional, report.RowsInserted, report.ErrorCode));
    }

    [Fact]
    public async Task ACommitThatFails_ReportsNoRow_AndLeavesNoTransactionOpen()
    {
        var (request, target) = Open();
        target.FailCommitWith = Error.Conflict("db.serialization", "Retry.");

        var report = await ConfirmAndRunAsync(request);

        Assert.Equal((false, 0L, "db.serialization"), (report.Applied, report.RowsInserted, report.ErrorCode));
        Assert.False(target.InTransaction);
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsReportedAsUnknown_NeverAsUndone()
    {
        var (request, target) = Open();
        target.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.Equal("transaction.commit_unknown", result.Error!.Code);
        Assert.False(target.InTransaction);
    }

    [Fact]
    public async Task ClosingTheSourceSession_InTheMiddle_UndoesTheTarget()
    {
        var lifetime = _sessions.Lifetime = new FakeLifetime();
        var (request, target) = Open();
        _target.InsertBatchRows = 1;
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (_, _) =>
        {
            lifetime.Close();
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 1, TimeSpan.Zero, null)));
        };

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.True(result.IsCancelled);
        Assert.False(target.InTransaction);
        Assert.Equal((0, 1), (target.Commits, target.Rollbacks));
        Assert.Equal(0, lifetime.Active);
    }

    // A target that has the keys 1 and 2; the source brings 1, 2 and 3.
    private (TransferRequest Request, FakeSession Target) OpenFilled(bool transactions = true, bool schema = true)
    {
        _targetRows = 2;
        _source.StreamRows = [[1, "x"], [2, "y"], [3, "z"]];
        _target.StreamRows = [[1L], [2L]];
        var capabilities = new List<CapabilityDescriptor> { Transfer };
        if (transactions)
        {
            capabilities.Add(Transactions);
        }

        if (schema)
        {
            capabilities.Add(new(CapabilityKeys.SchemaRead, CapabilityState.Complete));
        }

        var source = _sessions.Add(_source, false, [Transfer]);
        var target = _sessions.Add(_target, false, [.. capabilities]);
        return (new TransferRequest(source.Session.Descriptor.SessionId.Value, "table/main/t", target.Session.Descriptor.SessionId.Value, "table/main/u"), (FakeSession)target.Session);
    }

    [Fact]
    public async Task ATargetWithRows_TakesOnlyTheNewKeys_ByDefault()
    {
        var (request, target) = OpenFilled();

        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.Equal((2L, TransferExistingRows.SkipExisting), (asked.Analysis.TargetRows, asked.Analysis.EffectiveMode));
        Assert.Equal(["A"], asked.Analysis.KeyColumns);
        Assert.False(asked.Confirmation!.Destructive);

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation.Token }, null, Ct)).Value;

        Assert.True(report.Applied);
        Assert.Equal((3L, 1L, 2L, 0L), (report.RowsRead, report.RowsInserted, report.RowsSkipped, report.RowsDeleted));
        Assert.Equal(["insert A=3,B=z"], _target.Commands.Select(c => c.Text));
        Assert.Equal((1, 1, 0), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task Replacing_AsksAsDestructive_AndDeletesInsideTheTransaction()
    {
        var (request, target) = OpenFilled();
        request = request with { ExistingRows = TransferExistingRows.Replace };
        _target.InsertBatchRows = 10;
        _target.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
            [], command.Text.StartsWith("DELETE", StringComparison.Ordinal) ? 2 : 3, TimeSpan.Zero, null)));

        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.True(asked.Confirmation!.Destructive);
        Assert.Empty(_target.Commands);

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation.Token }, null, Ct)).Value;

        Assert.True(report.Applied);
        Assert.Equal((2L, 3L), (report.RowsDeleted, report.RowsInserted));
        Assert.StartsWith("DELETE FROM", _target.Commands[0].Text, StringComparison.Ordinal);
        Assert.Equal((1, 1, 0), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal("data.transfer.replace", Assert.Single(_audit.Items).Operation);
    }

    [Fact]
    public async Task TheTokenOfOneChoice_DoesNotServeAnother_NorAChangedNumberOfRowsToDelete()
    {
        var (request, _) = OpenFilled();
        var skip = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var replace = request with { ExistingRows = TransferExistingRows.Replace };

        var asked = (await UseCase().ExecuteAsync(replace with { ConfirmationToken = skip.Confirmation!.Token }, null, Ct)).Value;

        Assert.NotNull(asked.Confirmation);
        _targetRows = 5;
        var again = (await UseCase().ExecuteAsync(replace with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.NotNull(again.Confirmation);
        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task ARefusalWhileReplacing_UndoesTheDeletion()
    {
        var (request, target) = OpenFilled();
        _target.OnExecute = (command, _) => Task.FromResult(command.Text.StartsWith("DELETE", StringComparison.Ordinal)
            ? Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null))
            : Result<QueryExecutionResult>.Failure(new Error("db.duplicate_key", "duplicate", ErrorCategory.Constraint)));

        var report = await ConfirmAndRunAsync(request with { ExistingRows = TransferExistingRows.Replace });

        Assert.Equal((false, "transfer.target_rejected_row", "duplicate"), (report.Applied, report.ErrorCode, report.Message));
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Theory]
    [InlineData(false, true, "transfer.replace_needs_transaction")]
    [InlineData(true, false, null)]
    public async Task Replacing_IsRefused_WhenItCannotBeDoneSafely(bool transactions, bool schema, string? code)
    {
        var (request, _) = OpenFilled(transactions, schema);

        var result = await UseCase().ExecuteAsync(request with { ExistingRows = TransferExistingRows.Replace }, null, Ct);

        if (code is null)
        {
            // Without reading the structure there is no way to know who refers to the table.
            Assert.Equal(ErrorCategory.UnsupportedCapability, result.Error!.Category);
        }
        else
        {
            Assert.Equal(code, result.Value.ErrorCode);
            Assert.Null(result.Value.Confirmation);
        }

        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task ATargetWithRowsAndNoKey_AsksForAnotherChoice()
    {
        var (request, _) = OpenFilled();
        _target.Objects = [Column("A", "INTEGER"), Column("B", "VARCHAR(20)")];

        var refused = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.Equal(("transfer.skip_needs_key", 2L), (refused.ErrorCode, refused.Analysis.TargetRows));
        Assert.Null(refused.Confirmation);
        Assert.NotNull((await UseCase().ExecuteAsync(request with { ExistingRows = TransferExistingRows.AppendAll }, null, Ct)).Value.Confirmation);
    }

    [Fact]
    public async Task ATargetThatAnotherTableRefersTo_IsNotEmptied()
    {
        var (request, _) = OpenFilled();
        _target.Schema = new("fake", "1", null,
            [new SchemaTable(null, "child", [], null, [], [new SchemaForeignKey(null, ["u_id"], null, "u", ["A"], "CASCADE", "NO ACTION")], [], [])], []);

        var result = await UseCase().ExecuteAsync(request with { ExistingRows = TransferExistingRows.Replace }, null, Ct);

        Assert.Equal("transfer.target_referenced", result.Error!.Code);
        Assert.Empty(_target.Commands);
    }

    [Fact]
    public async Task TheToken_IsUsedOnce()
    {
        var (request, _) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var confirmed = request with { ConfirmationToken = asked.Confirmation!.Token };
        Assert.True((await UseCase().ExecuteAsync(confirmed, null, Ct)).Value.Applied);
        var sent = _target.Commands.Count;

        Assert.NotNull((await UseCase().ExecuteAsync(confirmed, null, Ct)).Value.Confirmation);
        Assert.Equal(sent, _target.Commands.Count);
    }

    [Fact]
    public async Task AnInsertCancelledByTheServer_IsACancelledResult_AndIsAudited()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Cancelled());

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.True(result.IsCancelled);
        Assert.False(target.InTransaction);
        Assert.Equal(AuditOutcome.Cancelled, Assert.Single(_audit.Items).Outcome);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(null)]
    public async Task AnInsertThatDoesNotWriteEveryRow_UndoesEverything(long? affected)
    {
        var (request, target) = Open();
        _target.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], affected, TimeSpan.Zero, null)));

        var report = await ConfirmAndRunAsync(request);

        Assert.Equal((false, "transfer.row_not_inserted", 0L), (report.Applied, report.ErrorCode, report.RowsInserted));
        Assert.Equal((0, 1), (target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task ASourceThatReturnsOtherColumns_CopiesNothing()
    {
        var (request, target) = Open();
        _source.StreamColumns = [new ColumnDefinition("a", "int", typeof(int), false)];

        var report = await ConfirmAndRunAsync(request);

        Assert.Equal((false, "transfer.columns_mismatch"), (report.Applied, report.ErrorCode));
        Assert.Empty(_target.Commands);
        Assert.False(target.InTransaction);
    }

    // What the driver could not read comes as "<type name>": it must never be written as if it were the value.
    [Fact]
    public async Task AValueTheDriverCouldNotRead_IsNotCopiedAsText()
    {
        _source.Objects = [Column("a", "INTEGER", key: true), Column("b", "ltree")];
        _source.StreamRows = [[1, "<public.ltree>"]];
        var (request, target) = Open();

        var report = await ConfirmAndRunAsync(request);

        Assert.Equal((false, "transfer.value_unreadable", 1L), (report.Applied, report.ErrorCode, report.FailedRow));
        Assert.Empty(_target.Commands);
        Assert.False(target.InTransaction);
    }

    [Theory]
    [InlineData("VARCHAR(20)", "<b>")]
    [InlineData("xml", "<a>1</a>")]
    [InlineData("xml", "<a/>")]
    public async Task TextThatOnlyLooksLikeIt_IsCopied(string type, string value)
    {
        _source.Objects = [Column("a", "INTEGER", key: true), Column("b", type)];
        _source.StreamRows = [[1, value]];
        var (request, _) = Open();

        Assert.True((await ConfirmAndRunAsync(request)).Applied);
    }

    [Fact]
    public async Task AZeroDate_IsWrittenAsNull_AndTheReportSaysHowMany()
    {
        _source.Objects = [Column("a", "INTEGER", key: true), Column("b", "DATETIME")];
        _target.Objects = [Column("A", "INTEGER", key: true), Column("B", "TIMESTAMP")];
        _source.StreamRows = [[1, "0000-00-00 00:00:00"], [2, new DateTime(2026, 1, 1)]];
        var (request, _) = Open();

        var report = await ConfirmAndRunAsync(request);

        Assert.True(report.Applied);
        Assert.Equal(1, report.ZeroDates);
    }

    [Fact]
    public async Task WithTheTransactionOfTheUserOpen_NothingRuns()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _sessions.Handles.Values.Single(h => ReferenceEquals(h.Session, target)).Transaction.Opened(DateTimeOffset.UnixEpoch);

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.Equal("session.transaction_open", result.Error!.Code);
        Assert.Empty(_target.Commands);
    }
}
