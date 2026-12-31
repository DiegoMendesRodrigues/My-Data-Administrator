using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Comparison;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.DataComparison;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Engines.Migration;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>
/// Comparing and synchronizing the rows of two tables (RF-MDA-045, ADR-MDA-076): what the real databases of the integration
/// tests cannot show, which is what happens when a command, the commit or the connection fails in the middle.
/// </summary>
public sealed class DataComparisonTests
{
    private static readonly CapabilityDescriptor[] Everything =
    [
        new(CapabilityKeys.DataBrowse, CapabilityState.Complete), new(CapabilityKeys.DataEdit, CapabilityState.Complete),
        new(CapabilityKeys.Transactions, CapabilityState.Complete), new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
    ];

    private readonly FakeConnector _source = new("src");
    private readonly FakeConnector _target = new("dst");
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAuditRepository _audit = new();
    private readonly IServiceProvider _security;
    private readonly IRowComparer _comparer = new ServiceCollection().AddMdaMigration().BuildServiceProvider().GetRequiredService<IRowComparer>();

    // Row 1 is the same, 2 is different, 3 is only in the source and 4 only in the target.
    private readonly List<object?[]> _sourceRows = [[1, "one"], [2, "two"], [3, "three"]];
    private readonly List<object?[]> _targetRows = [[1, "one"], [2, "old"], [4, "four"]];

    /// <summary>Answers a write of the target; by default one row changed.</summary>
    private Func<DatabaseCommand, Result<QueryExecutionResult>> _write = _ => Affected(1);

    public DataComparisonTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        foreach (var (connector, rows) in new[] { (_source, _sourceRows), (_target, _targetRows) })
        {
            connector.Objects = [Column("a", "INTEGER", key: true), Column("b", "VARCHAR(20)")];
            connector.CountRows = () => rows.Count;
            connector.StreamRows = rows;
            connector.StreamsOnlyWhatWasAsked = true;
            connector.OnExecute = (command, _) => Task.FromResult(
                command.Text.StartsWith("select", StringComparison.Ordinal) ? ByKey(connector, rows) : _write(command));
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IEnumerable<string> Writes => _target.Commands.Select(c => c.Text).Where(t => !t.StartsWith("select", StringComparison.Ordinal));

    private FakeSession Target => (FakeSession)_sessions.Handles.Values.Single(h => ReferenceEquals(h.Connector, _target)).Session;

    private static Result<QueryExecutionResult> Affected(long? rows) => new QueryExecutionResult([], rows, TimeSpan.Zero, null);

    private static Result<QueryExecutionResult> ByKey(FakeConnector connector, IEnumerable<object?[]> rows)
    {
        static string Id(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture)!;
        var found = rows.Where(r => connector.LastKeys.Any(k => Id(k[0]) == Id(r[0]))).ToList();
        return new QueryExecutionResult([new QueryResultSet(connector.StreamColumns, Rows(found))], null, TimeSpan.Zero, null);
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(IEnumerable<object?[]> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private DataCompareRequest Open(bool readOnly = false, params CapabilityDescriptor[]? target)
    {
        var from = _sessions.Add(_source, false, Everything);
        var to = _sessions.Add(_target, readOnly, target is { Length: > 0 } ? target : Everything);
        return new DataCompareRequest(from.Session.Descriptor.SessionId.Value, "table/main/t", to.Session.Descriptor.SessionId.Value, "table/main/u");
    }

    private CompareTableDataUseCase Comparing() => new(_sessions, _comparer, SqlEngine.Classifier, new QueryExecutionLimits());

    private SyncTableDataUseCase Syncing() => new(
        _sessions, _comparer, SqlEngine.Classifier, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(new InMemoryPreferenceRepository()), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits());

    private async Task<DataComparisonDto> CompareAsync(DataCompareRequest request) => (await Comparing().CompareAsync(request, null, Ct)).Value;

    /// <summary>Compares, asks for the confirmation and gives back what is sent with it.</summary>
    private async Task<SyncDataRequest> ConfirmedAsync(DataCompareRequest request)
    {
        var sync = new SyncDataRequest(await CompareAsync(request), Insert: true, Update: true, Delete: true);
        var asked = (await Syncing().ExecuteAsync(sync, null, Ct)).Value;
        Assert.Equal(SyncDataStatus.ConfirmationRequired, asked.Status);
        Assert.Empty(Writes);
        return sync with { ConfirmationToken = asked.Confirmation!.Token };
    }

    private async Task<Result<SyncDataResultDto>> SyncAsync(DataCompareRequest request) =>
        await Syncing().ExecuteAsync(await ConfirmedAsync(request), null, Ct);

    private void AssertUndone(AuditOutcome outcome)
    {
        Assert.False(Target.InTransaction);
        Assert.Equal((0, 1), (Target.Commits, Target.Rollbacks));
        Assert.Equal(outcome, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task TheComparison_CountsEachKindOfDifference()
    {
        var compared = await CompareAsync(Open());

        Assert.Equal((1, 1, 1, 1), (compared.Same, compared.Different, compared.OnlySource, compared.OnlyTarget));
        Assert.Empty(Writes);
    }

    [Fact]
    public async Task AKeyThatRepeats_StopsTheComparison()
    {
        _sourceRows.Add([1, "again"]);

        Assert.Equal("compare.duplicate_key", (await Comparing().CompareAsync(Open(), null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task ATableAboveTheLimit_IsNotRead()
    {
        _target.CountRows = () => DataCompareLimits.MaxRows + 1;

        Assert.Equal("compare.too_large", (await Comparing().CompareAsync(Open(), null, Ct)).Error!.Code);
        Assert.Null(_source.LastStreamCommand);
    }

    [Fact]
    public async Task AFailureWhileReading_IsTheResult_NeverAPartialCount()
    {
        _target.StreamFailure = new Error("db.connection_lost", "dropped", ErrorCategory.Network);

        Assert.Equal("db.connection_lost", (await Comparing().CompareAsync(Open(), null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task ASnapshot_IsAlwaysReleased_EvenWhenTheReadFails()
    {
        _target.SnapshotIsolationLevel = "SNAPSHOT";
        _target.StreamFailure = new Error("db.failed", "x", ErrorCategory.Provider);

        await Comparing().CompareAsync(Open(), null, Ct);

        Assert.Equal((1, 1, false), (Target.Begins, Target.Rollbacks, Target.InTransaction));
    }

    [Fact]
    public async Task AValueTheDriverCannotRead_TakesTheColumnOut_AndInTheKeyStopsEverything()
    {
        _source.Objects = _target.Objects = [Column("a", "INTEGER", key: true), Column("b", "ltree")];
        _sourceRows[0][1] = "<ltree>";
        _targetRows[0][1] = "<ltree>";

        var compared = await CompareAsync(Open());

        Assert.False(compared.Columns.Single(c => c.Source == "b").IsComparable);
        Assert.Equal(0, compared.Different);

        _source.Objects = _target.Objects = [Column("a", "ltree", key: true), Column("b", "VARCHAR(20)")];
        _sourceRows[0][0] = "<ltree>";
        Assert.Equal("compare.key_not_comparable", (await Comparing().CompareAsync(Open(), null, Ct)).Error!.Code);
    }

    [Fact]
    public async Task TheSync_DeletesUpdatesAndInserts_InOneTransaction()
    {
        var result = await SyncAsync(Open());

        Assert.Equal((SyncDataStatus.Applied, 1, 1, 1), (result.Value.Status, result.Value.Inserts, result.Value.Updates, result.Value.Deletes));
        Assert.Equal(["delete 4", "update b=two where 2", "insert a=3,b=three"], Writes);
        Assert.Equal((1, 1, 0), (Target.Begins, Target.Commits, Target.Rollbacks));
        Assert.Equal("SERIALIZABLE", Target.LastBegin!.IsolationLevel);
        Assert.Equal((AuditOutcome.Succeeded, "data.sync"), (Assert.Single(_audit.Items).Outcome, _audit.Items[0].Operation));
    }

    [Fact]
    public async Task WithoutTheSerializableLevel_TheDefaultOneIsUsed()
    {
        var request = Open();
        Target.RefusedLevel = "SERIALIZABLE";

        Assert.Equal(SyncDataStatus.Applied, (await SyncAsync(request)).Value.Status);
        Assert.Null(Target.LastBegin!.IsolationLevel);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(2L)]
    [InlineData(null)]
    public async Task ACommandThatDoesNotChangeExactlyOneRow_UndoesEverything(long? affected)
    {
        _write = command => Affected(command.Text.StartsWith("update", StringComparison.Ordinal) ? affected : 1);

        var result = await SyncAsync(Open());

        Assert.Equal(SyncDataStatus.Conflict, result.Value.Status);
        AssertUndone(AuditOutcome.Failed);
    }

    [Fact]
    public async Task ARowThatChangedAfterTheComparison_IsNotOverwritten()
    {
        var request = await ConfirmedAsync(Open());
        _targetRows[1][1] = "changed by someone";

        var result = await Syncing().ExecuteAsync(request, null, Ct);

        Assert.Equal(SyncDataStatus.Conflict, result.Value.Status);
        Assert.DoesNotContain(Writes, w => w.StartsWith("update", StringComparison.Ordinal));
        AssertUndone(AuditOutcome.Failed);
    }

    [Fact]
    public async Task ACommandTheDatabaseRefuses_UndoesEverything()
    {
        _write = command => command.Text.StartsWith("insert", StringComparison.Ordinal)
            ? new Error("db.constraint", "refused", ErrorCategory.Constraint)
            : Affected(1);

        var result = await SyncAsync(Open());

        Assert.Equal(SyncDataStatus.Failed, result.Value.Status);
        AssertUndone(AuditOutcome.Failed);
    }

    [Fact]
    public async Task ACommandCancelledByTheServer_UndoesEverything()
    {
        _write = _ => Result<QueryExecutionResult>.Cancelled();

        Assert.True((await SyncAsync(Open())).IsCancelled);
        AssertUndone(AuditOutcome.Cancelled);
    }

    [Fact]
    public async Task CancellingInTheMiddle_UndoesEverything()
    {
        var request = await ConfirmedAsync(Open());
        using var cancel = new CancellationTokenSource();
        _write = _ =>
        {
            cancel.Cancel();
            return Affected(1);
        };

        Assert.True((await Syncing().ExecuteAsync(request, null, cancel.Token)).IsCancelled);
        AssertUndone(AuditOutcome.Cancelled);
    }

    [Fact]
    public async Task ACommitWhoseAnswerIsLost_IsUnknown_NeverApplied()
    {
        var request = Open();
        Target.FailCommitWith = new Error("db.connection_lost", "dropped", ErrorCategory.Network);

        var result = await SyncAsync(request);

        Assert.Equal(SyncDataStatus.CommitUnknown, result.Value.Status);
        Assert.Contains("transaction.commit_unknown", Assert.Single(_audit.Items).DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheToken_IsForOneRun_AndOnlyForWhatWasConfirmed()
    {
        var request = await ConfirmedAsync(Open());

        // The same token with other operations: asked again, nothing written.
        var other = await Syncing().ExecuteAsync(request with { Delete = false }, null, Ct);
        Assert.Equal(SyncDataStatus.ConfirmationRequired, other.Value.Status);
        Assert.Empty(Writes);

        var token = other.Value.Confirmation!.Token;
        Assert.Equal(SyncDataStatus.Applied, (await Syncing().ExecuteAsync(request with { Delete = false, ConfirmationToken = token }, null, Ct)).Value.Status);
        var written = Writes.Count();
        Assert.Equal(SyncDataStatus.ConfirmationRequired, (await Syncing().ExecuteAsync(request with { Delete = false, ConfirmationToken = token }, null, Ct)).Value.Status);
        Assert.Equal(written, Writes.Count());
    }

    [Fact]
    public async Task AReadOnlyTarget_IsBlockedAndAudited()
    {
        var sync = new SyncDataRequest(await CompareAsync(Open(readOnly: true)), true, true, true);

        Assert.Equal("query.read_only_violation", (await Syncing().ExecuteAsync(sync, null, Ct)).Error!.Code);
        Assert.Empty(Writes);
        Assert.Equal(AuditOutcome.Blocked, Assert.Single(_audit.Items).Outcome);
    }

    [Fact]
    public async Task ATargetWithoutTransactions_IsRefused()
    {
        var request = Open(false, [.. Everything.Where(c => c.Key != CapabilityKeys.Transactions)]);

        var result = await Syncing().ExecuteAsync(new SyncDataRequest(await CompareAsync(request), true, true), null, Ct);

        Assert.Equal("capability.unsupported", result.Error!.Code);
        Assert.Empty(Writes);
    }

    [Fact]
    public async Task WithTheTransactionOfTheUserOpen_NothingRuns()
    {
        var request = await ConfirmedAsync(Open());
        _sessions.Handles.Values.Single(h => ReferenceEquals(h.Connector, _target)).Transaction.Opened(DateTimeOffset.UnixEpoch);

        Assert.Equal("session.transaction_open", (await Syncing().ExecuteAsync(request, null, Ct)).Error!.Code);
        Assert.Empty(Writes);
    }

    [Fact]
    public async Task AnIncompleteList_IsRefused_InsteadOfSynchronizingPart()
    {
        var compared = await CompareAsync(Open());

        var none = await Syncing().ExecuteAsync(new SyncDataRequest(compared, false, false), null, Ct);
        var missing = await Syncing().ExecuteAsync(new SyncDataRequest(compared with { OnlySource = 2 }, true, false), null, Ct);
        var tooMany = await Syncing().ExecuteAsync(
            new SyncDataRequest(compared with { OnlySource = DataCompareLimits.MaxChanges + 1 }, true, false), null, Ct);

        Assert.Equal(
            ("compare.nothing_to_sync", "compare.request_invalid", "compare.sync_too_large"),
            (none.Error!.Code, missing.Error!.Code, tooMany.Error!.Code));
        Assert.Empty(Writes);
    }

    // SET IDENTITY_INSERT belongs to the session: left on, the next insert of the user in another table would fail.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IdentityInsert_IsTurnedOff_EvenWhenAnInsertFails(bool fails)
    {
        _target.Schema = new SchemaSnapshot("fake", null, null,
            [new SchemaTable(null, "u", [new SchemaColumn("a", "int", null, null, null, null, false, null, true)], null, [], [], [], [])], []);
        _target.IdentityCommands = (
            new DatabaseCommand("identity on", new Dictionary<string, object?>(), null, false),
            new DatabaseCommand("identity off", new Dictionary<string, object?>(), null, false));
        _write = command => fails && command.Text.StartsWith("insert", StringComparison.Ordinal)
            ? new Error("db.constraint", "refused", ErrorCategory.Constraint)
            : Affected(1);

        var result = await SyncAsync(Open());

        Assert.Equal(fails ? SyncDataStatus.Failed : SyncDataStatus.Applied, result.Value.Status);
        Assert.Equal(["identity on", "insert a=3,b=three", "identity off"], Writes.Skip(2));
    }

    [Fact]
    public async Task TheConfirmation_NamesTheKeysThatPointToTheTable()
    {
        _target.Schema = new SchemaSnapshot("fake", null, null,
            [new SchemaTable(null, "orders", [], null, [], [new SchemaForeignKey("fk", ["u_id"], null, "u", ["a"], "CASCADE", "NO ACTION")], [], [])], []);
        var sync = new SyncDataRequest(await CompareAsync(Open()), false, false, Delete: true);

        var asked = (await Syncing().ExecuteAsync(sync, null, Ct)).Value;

        Assert.Equal("orders (u_id) ON DELETE CASCADE", Assert.Single(asked.ReferencingKeys));
        Assert.True(asked.Confirmation!.Destructive);
    }
}
