using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataTransfer;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Copying the data of a database: empty target tables, parents first, one confirmation, one transaction (ADR-MDA-064).</summary>
public sealed class CopyDatabaseTests
{
    private static readonly CapabilityDescriptor[] All =
    [
        new(CapabilityKeys.DataTransfer, CapabilityState.Complete),
        new(CapabilityKeys.SchemaRead, CapabilityState.Complete),
        new(CapabilityKeys.Transactions, CapabilityState.Complete),
    ];

    private readonly FakeConnector _source = new("src");
    private readonly FakeConnector _target = new("dst");
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
    private readonly InMemoryPreferenceRepository _preferences = new();
    private readonly InMemoryAuditRepository _audit = new();
    private readonly FakePlanner _planner = new();
    private readonly IServiceProvider _security;
    private readonly ListLogger _log = new();
    private long _targetRows;

    public CopyDatabaseTests()
    {
        _security = QueryUseCaseFactory.NewSecurity(_time);
        _source.Objects = [Column("a", "INTEGER", key: true)];
        _target.Objects = [Column("a", "INTEGER", key: true)];
        var parent = Table("parent");
        var child = Table("child");
        _source.Schema = new("fake", "1", "db", [child, parent], []);
        _target.Schema = new("fake", "1", "db", [child, parent], []);
        _planner.Create = new SchemaChangePlan([new CreateTableChange(parent, new HashSet<SchemaForeignKey>()), new CreateTableChange(child, new HashSet<SchemaForeignKey>())], []);
        _source.OnExecute = (_, _) => Count(2);
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(_targetRows)
            : Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
        _target.InsertBatchRows = 10;
        _source.StreamColumns = [new ColumnDefinition("a", "integer", typeof(long), false)];
        _source.StreamRows = [[1], [2]];
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<Result<QueryExecutionResult>> Count(long count) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
        [new QueryResultSet([new ColumnDefinition("n", "bigint", typeof(long), false)], Rows(count))], null, TimeSpan.Zero, null)));

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(long count)
    {
        yield return [count];
        await Task.CompletedTask;
    }

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private static SchemaTable Table(string name) =>
        new(null, name, [new SchemaColumn("a", "integer", null, null, null, null, false, null, false)], null, [], [], [], []);

    private sealed class Tables : IListTablesUseCase
    {
        public Task<Result<IReadOnlyList<TableRefDto>>> ExecuteAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<TableRefDto>>.Success(
                [new("table/main/child", "main", "child"), new("table/main/parent", "main", "parent"), new("table/other/parent", "other", "parent")]));
    }

    private CopyDatabaseUseCase UseCase() => new(
        _sessions, new Tables(), _planner, SqlEngine.Classifier, _security.GetRequiredService<IRiskEvaluator>(), _security.GetRequiredService<IConfirmationTokens>(),
        new AuditRecorder(_audit, new AuditSettingsStore(_preferences), new AuditInsertCounter(), _time, NullLogger<AuditRecorder>.Instance),
        new QueryExecutionLimits(), _time, _log);

    private (CopyDatabaseRequest Request, FakeSession Target) Open()
    {
        var source = _sessions.Add(_source, false, All);
        var target = _sessions.Add(_target, false, All);
        return (new CopyDatabaseRequest(source.Session.Descriptor.SessionId.Value, target.Session.Descriptor.SessionId.Value), (FakeSession)target.Session);
    }

    [Fact]
    public async Task FirstCall_OnlyAnalyses_AndTheTokenThenCopiesEveryTableInOneTransaction()
    {
        var (request, target) = Open();

        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.False(asked.Applied);
        Assert.Equal((2, 4L), (asked.Tables, asked.SourceRows));
        Assert.Equal(0, target.Begins);

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.Equal(4, report.RowsCopied);
        Assert.Equal((1, 1, 0), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal("data.transfer", Assert.Single(_audit.Items).Operation);
    }

    [Fact]
    public async Task ATargetWithRows_IsRefused_AndNothingIsWritten()
    {
        var (request, target) = Open();
        _targetRows = 1;

        var result = await UseCase().ExecuteAsync(request, null, Ct);

        Assert.Equal("copy.target_not_empty", result.Value.ErrorCode);
        Assert.Null(result.Value.Confirmation);
        Assert.Equal(["parent", "child"], result.Value.SkippedTables);
        Assert.Equal(0, target.Begins);
    }

    [Fact]
    public async Task ATableWithRows_IsLeftAsItIs_AndTheEmptyOnesAreFilled()
    {
        var (request, target) = Open();
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(command.Text.Contains("parent", StringComparison.Ordinal) ? 1 : 0)
            : Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));

        var analysis = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = analysis.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.Equal(2, report.RowsCopied);
        Assert.Equal(["parent"], report.SkippedTables);
        Assert.Equal(1, target.Commits);
    }

    [Fact]
    public async Task ReplacingTheTarget_EmptiesTheChildrenFirst_AndCopiesInTheSameTransaction()
    {
        var (request, target) = Open();
        _targetRows = 3;
        var written = new List<string>();
        _target.OnExecute = (command, _) =>
        {
            if (command.Text.StartsWith("SELECT", StringComparison.Ordinal))
            {
                return Count(3);
            }

            written.Add(command.Text);
            return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], command.Text.Split(';').Length, TimeSpan.Zero, null)));
        };
        var replace = request with { ReplaceTarget = true };

        var asked = (await UseCase().ExecuteAsync(replace, null, Ct)).Value;
        Assert.NotNull(asked.Confirmation);
        Assert.All(asked.Details, d => Assert.Equal(3, d.TargetRows));
        Assert.Empty(written);

        var report = (await UseCase().ExecuteAsync(replace with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.StartsWith("DELETE FROM", written[0], StringComparison.Ordinal);
        Assert.Contains("child", written[0], StringComparison.Ordinal);
        Assert.Contains("parent", written[1], StringComparison.Ordinal);
        Assert.Equal((1, 1, 0), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task AFailureInTheSecondTable_UndoesEverything()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var inserts = 0;
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(0)
            : Task.FromResult(++inserts == 2
                ? Result<QueryExecutionResult>.Failure(Error.Conflict("db.duplicate_key", "duplicate"))
                : Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 2, TimeSpan.Zero, null)));

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.False(report.Applied);
        Assert.Equal(("db.duplicate_key", "child", 0L), (report.ErrorCode, report.FailedTable, report.RowsCopied));
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    // The rows counted in the analysis may no longer be the ones that were copied.
    [Fact]
    public async Task TheReport_ShowsTheRowsReallyCopied_OfEachTable()
    {
        var (request, _) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _source.StreamRows = [[1], [2], [3]];

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.Equal(6, report.RowsCopied);
        Assert.All(report.Details, d => Assert.Equal((2L, 3L), (d.SourceRows, d.RowsCopied)));
    }

    [Theory]
    [InlineData("REPEATABLE READ", 1)]
    [InlineData(null, 0)]
    public async Task TheSource_IsReadFromOneSnapshot_WhereTheDatabaseHasIt(string? level, int begins)
    {
        _source.SnapshotIsolationLevel = level;
        var (request, _) = Open();
        var source = (FakeSession)_sessions.Handles.Values.Single(h => h.Connector == _source).Session;
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.Equal((begins, 0, begins), (source.Begins, source.Commits, source.Rollbacks));
        Assert.Equal(level, source.LastBegin?.IsolationLevel);
        Assert.False(source.InTransaction);
    }

    // A transaction the user left open in the source is not ours to undo.
    [Fact]
    public async Task ATransactionAlreadyOpenInTheSource_StaysOpen()
    {
        _source.SnapshotIsolationLevel = "REPEATABLE READ";
        var (request, _) = Open();
        var source = (FakeSession)_sessions.Handles.Values.Single(h => h.Connector == _source).Session;
        await source.BeginTransactionAsync(new TransactionOptions(null, false), Ct);
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.True(source.InTransaction);
    }

    [Fact]
    public async Task TwoSessionsOfTheSameConnection_AreRefused()
    {
        var id = Domain.Common.ConnectionId.New();
        var source = _sessions.AddFor(id, _source, false, All);
        var target = _sessions.AddFor(id, _target, false, All);

        var result = await UseCase().ExecuteAsync(
            new CopyDatabaseRequest(source.Session.Descriptor.SessionId.Value, target.Session.Descriptor.SessionId.Value) { ReplaceTarget = true }, null, Ct);

        Assert.Equal("transfer.same_session", result.Error!.Code);
    }

    // Emptying a large table may take longer than the limit of an ordinary command.
    [Fact]
    public async Task EmptyingATable_UsesTheLongTimeout_AndIsConfirmedAsDestructive()
    {
        var (request, _) = Open();
        _targetRows = 3;
        var replace = request with { ReplaceTarget = true };
        var asked = (await UseCase().ExecuteAsync(replace, null, Ct)).Value;
        Assert.True(asked.Confirmation!.Destructive);
        _target.Commands.Clear();

        await UseCase().ExecuteAsync(replace with { ConfirmationToken = asked.Confirmation.Token }, null, Ct);

        var limits = new QueryExecutionLimits();
        Assert.All(
            _target.Commands.Where(c => c.Text.StartsWith("DELETE", StringComparison.Ordinal)),
            c => Assert.Equal(limits.MaxCommandTimeoutSeconds, c.TimeoutSeconds));
        Assert.Contains(_target.Commands, c => c.Text.StartsWith("DELETE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATableMissingInTheTarget_IsRefused()
    {
        var (request, _) = Open();
        _target.Schema = new("fake", "1", "db", [Table("child")], []);

        Assert.Equal("copy.table_missing", (await UseCase().ExecuteAsync(request, null, Ct)).Error!.Code);
    }

    private sealed class ListLogger : ILogger<CopyDatabaseUseCase>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + exception);
    }

    [Fact]
    public async Task AConfirmationInTime_IsAccepted_EvenWhenCountingAgainTakesLongerThanItsLifetime()
    {
        var (request, _) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _time.Advance(TimeSpan.FromSeconds(90));
        _source.OnExecute = (_, _) =>
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            return Count(2);
        };

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
    }

    [Fact]
    public async Task AConfirmationThatArrivesLate_IsAskedAgain()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _time.Advance(TimeSpan.FromMinutes(3));

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.False(report.Applied);
        Assert.NotNull(report.Confirmation);
        Assert.Equal(0, target.Begins);
    }

    [Fact]
    public async Task AnUnexpectedException_UndoesTheCopy_IsAudited_AndItsMessageStaysOutOfTheLog()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(0)
            : throw new FormatException("Could not parse secret-value");

        var result = await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);

        Assert.Equal("copy.unexpected", result.Error!.Code);
        Assert.Equal((1, 0, 1), (target.Begins, target.Commits, target.Rollbacks));
        Assert.Equal("data.transfer", Assert.Single(_audit.Items).Operation);
        Assert.Equal("Copy ended: copy.unexpected", _log.Lines[^1]);
        Assert.Contains(_log.Lines, l => l.Contains("System.FormatException", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Lines, l => l.Contains("secret-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EveryEnd_IsLogged()
    {
        var (request, _) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct);
        await UseCase().ExecuteAsync(request with { TargetSessionId = Guid.NewGuid() }, null, Ct);
        _targetRows = 1;
        await UseCase().ExecuteAsync(request, null, Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _source.OnExecute = (_, token) => throw new OperationCanceledException(token);
        await UseCase().ExecuteAsync(request, null, cancelled.Token);

        Assert.Equal(
            ["query.confirmation_required", "applied", "session.not_found", "copy.target_not_empty", Error.Cancelled.Code],
            _log.Lines.Where(l => l.StartsWith("Copy ended: ", StringComparison.Ordinal)).Select(l => l["Copy ended: ".Length..]));
    }

    private static Task<Result<QueryExecutionResult>> Written(int rows) =>
        Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], rows, TimeSpan.Zero, null)));

    private static readonly Error Dropped = new("dst.connection_lost", "dropped", ErrorCategory.Network, IsTransient: true);

    [Fact]
    public async Task AConnectionThatDropsBeforeTheCommit_StartsTheWholeCopyOnceMore()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var inserts = 0;
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(0)
            : ++inserts == 2 ? Task.FromResult(Result<QueryExecutionResult>.Failure(Dropped)) : Written(2);

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.True(report.Applied, report.ErrorCode);
        Assert.Equal(4, report.RowsCopied);
        Assert.Equal((2, 1, 1), (target.Begins, target.Commits, target.Rollbacks));
    }

    [Fact]
    public async Task AConnectionThatKeepsDropping_EndsWithItsReason()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        _target.OnExecute = (command, _) => command.Text.StartsWith("SELECT", StringComparison.Ordinal)
            ? Count(0)
            : Task.FromResult(Result<QueryExecutionResult>.Failure(Dropped));

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal((false, "dst.connection_lost", "dropped"), (report.Applied, report.ErrorCode, report.Message));
        Assert.Equal((2, 0, 2), (target.Begins, target.Commits, target.Rollbacks));
    }

    // Rows that stayed (a table without transactions) mean that the target is no longer what was confirmed.
    [Fact]
    public async Task AfterADrop_ATargetThatChanged_IsNotWrittenAgain()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        var dropped = false;
        _target.OnExecute = (command, _) =>
        {
            if (command.Text.StartsWith("SELECT", StringComparison.Ordinal))
            {
                return Count(dropped ? 2 : 0);
            }

            dropped = true;
            return Task.FromResult(Result<QueryExecutionResult>.Failure(Dropped));
        };

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.False(report.Applied);
        Assert.Equal(1, target.Begins);
    }

    [Fact]
    public async Task AConnectionThatDropsDuringTheCommit_IsReportedAsUnknown_AndNeverRunsAgain()
    {
        var (request, target) = Open();
        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;
        target.FailCommitWith = Dropped;

        var report = (await UseCase().ExecuteAsync(request with { ConfirmationToken = asked.Confirmation!.Token }, null, Ct)).Value;

        Assert.Equal((false, "copy.commit_unknown"), (report.Applied, report.ErrorCode));
        Assert.Equal(1, target.Begins);
    }

    [Fact]
    public async Task AConnectionThatDropsInTheAnalysis_AnalysesOnceMore()
    {
        var (request, _) = Open();
        var reads = 0;
        _source.OnExecute = (_, _) => ++reads == 1 ? Task.FromResult(Result<QueryExecutionResult>.Failure(Dropped)) : Count(2);

        var asked = (await UseCase().ExecuteAsync(request, null, Ct)).Value;

        Assert.NotNull(asked.Confirmation);
    }
}
