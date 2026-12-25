using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.Metadata;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.Application.Sessions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Domain.Queries;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class QueryAndSessionUseCaseTests
{
    private static readonly CapabilityDescriptor CanExecute = new(CapabilityKeys.QueryExecute, CapabilityState.Complete);
    private static readonly CapabilityDescriptor CanBrowse = new(CapabilityKeys.MetadataBrowse, CapabilityState.Partial);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FixedStatementClassifier _classifier = new();
    private readonly FakeTimeProvider _time = new();
    private QueryExecutionLimits _limits = new() { MaxRowsPerPage = 2, MaxSqlLength = 50, MaxCommandTimeoutSeconds = 60 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly InMemoryQueryHistoryRepository _history = new();
    private readonly InMemoryPreferenceRepository _preferences = new();

    private readonly InMemoryAuditRepository _audit = new();
    private IServiceProvider? _security;

    private IServiceProvider Security => _security ??= QueryUseCaseFactory.NewSecurity(_time);

    private ExecuteQueryUseCase QueryUseCase() =>
        QueryUseCaseFactory.Create(_sessions, _classifier, _limits, _time, Recorder(), Security, _audit, _preferences);

    private QueryHistoryRecorder Recorder() =>
        new(_history, new QueryHistorySettingsStore(_preferences), SqlEngine.Detector, new QueryHistoryInsertCounter(), _time,
            NullLogger<QueryHistoryRecorder>.Instance);

    private static QueryExecutionRequest Request(Guid sessionId, string sql = "select 1", int? timeout = null) =>
        new(sessionId, sql, QueryExecutionMode.Script, timeout, new Dictionary<string, object?>());

    private Guid OpenSession(bool readOnly = false, params CapabilityDescriptor[] capabilities) =>
        _sessions.Add(_connector, readOnly, capabilities.Length == 0 ? [CanExecute] : capabilities)
            .Session.Descriptor.SessionId.Value;

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(
        int count, Action onRead, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onRead();
            await Task.Yield();
            yield return [i, $"row {i}"];
        }
    }

    [Fact]
    public async Task Execute_ReturnsBoundedFirstPageAndStopsReading()
    {
        var read = 0;
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
            [new QueryResultSet([new ColumnDefinition("id", "INTEGER", typeof(long), false)], Rows(100, () => read++))],
            RowsAffected: null, TimeSpan.Zero, null)));

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession()), null, Ct);

        var summary = result.Value;
        Assert.True(summary.Succeeded);
        Assert.NotEqual(Guid.Empty, summary.OperationId);
        var page = Assert.Single(summary.ResultPages);
        Assert.Equal(2, page.Rows.Count);
        Assert.True(page.HasMoreRows);
        Assert.Equal("INTEGER", Assert.Single(page.Columns).DataType);
        Assert.True(read <= 3, $"Read {read} rows for a page of 2.");
    }

    [Fact]
    public async Task Execute_PassesCommandWithDefaultTimeoutAndIntent()
    {
        _limits = _limits with { DefaultCommandTimeoutSeconds = 42 };

        await QueryUseCase().ExecuteAsync(Request(OpenSession()), null, Ct);

        Assert.Equal(42, _connector.LastCommand!.TimeoutSeconds);
        Assert.True(_connector.LastCommand.IsReadOnlyIntent);
    }

    [Theory]
    [InlineData(StatementIntent.Write)]
    [InlineData(StatementIntent.SchemaChange)]
    [InlineData(StatementIntent.Administrative)]
    [InlineData(StatementIntent.Unknown)]
    public async Task Execute_ReadOnlyConnection_BlocksAnythingButReads(StatementIntent intent)
    {
        _classifier.Intent = intent;

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(readOnly: true)), null, Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Equal(ErrorCategory.Authorization, result.Error.Category);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task Execute_ReadOnlyConnection_AllowsReads()
    {
        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(readOnly: true)), null, Ct);

        Assert.True(result.Value.Succeeded);
    }

    [Theory]
    [InlineData("   ", null, "query.sql_required")]
    [InlineData("select 'this command is far longer than fifty chars'", null, "query.sql_too_long")]
    [InlineData("select 1", 0, "query.timeout_out_of_range")]
    [InlineData("select 1", 61, "query.timeout_out_of_range")]
    public async Task Execute_RejectsInvalidRequest(string sql, int? timeout, string code)
    {
        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), sql, timeout), null, Ct);

        Assert.Equal(code, result.Error!.Code);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task Execute_UnknownSession_Fails() =>
        Assert.Equal(
            "session.not_found",
            (await QueryUseCase().ExecuteAsync(Request(Guid.NewGuid()), null, Ct)).Error!.Code);

    [Fact]
    public async Task Execute_UndeclaredCapability_IsUnsupported()
    {
        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(capabilities: CanBrowse)), null, Ct);

        Assert.True(result.IsUnsupported);
    }

    [Fact]
    public async Task Execute_ProviderError_IsReportedInSummary()
    {
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Failure(
            new Error("sql.syntax", "near 'selec'", ErrorCategory.Syntax)));

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession()), null, Ct);

        Assert.False(result.Value.Succeeded);
        Assert.Equal("sql.syntax", result.Value.ErrorCode);
        Assert.Empty(result.Value.ResultPages);
    }

    [Fact]
    public async Task Execute_UserCancellation_ReturnsCancelled()
    {
        using var cts = new CancellationTokenSource();
        _connector.OnExecute = async (_, token) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
            return Result<QueryExecutionResult>.Failure(Error.Cancelled);
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession()), null, cts.Token);

        Assert.True(result.IsCancelled);
    }

    [Fact]
    public async Task Execute_Timeout_IsReportedInSummary()
    {
        _connector.OnExecute = async (_, token) =>
        {
            _time.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(Timeout.Infinite, token);
            return Result<QueryExecutionResult>.Failure(Error.Cancelled);
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), timeout: 10), null, Ct);

        Assert.False(result.Value.Succeeded);
        Assert.Equal("query.timeout", result.Value.ErrorCode);
    }

    [Fact]
    public async Task Execute_ConnectorReportsCancelledAfterTimeout_IsTimeout()
    {
        _connector.OnExecute = (_, _) =>
        {
            _time.Advance(TimeSpan.FromSeconds(10));
            return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), timeout: 10), null, Ct);

        Assert.Equal("query.timeout", result.Value.ErrorCode);
    }

    [Fact]
    public async Task ListMetadata_DelegatesWhenCapabilityIsDeclared()
    {
        _connector.Objects = [new DatabaseObject("main", "main", DatabaseObjectKind.Catalog, null, null, null, null,
            null, null, new Dictionary<string, string?>())];
        var sessionId = OpenSession(capabilities: CanBrowse);

        var result = await new ListMetadataUseCase(_sessions)
            .ExecuteAsync(sessionId, new MetadataQuery(null, null, null, 100, null), Ct);

        Assert.Equal("main", Assert.Single(result.Value).Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ListMetadataUseCase.MaxPageSize + 1)]
    public async Task ListMetadata_RejectsPageSizeOutOfRange(int pageSize)
    {
        var result = await new ListMetadataUseCase(_sessions)
            .ExecuteAsync(OpenSession(capabilities: CanBrowse), new MetadataQuery(null, null, null, pageSize, null), Ct);

        Assert.Equal("metadata.page_size_out_of_range", result.Error!.Code);
    }

    [Fact]
    public async Task ListMetadata_WithoutCapability_IsUnsupported()
    {
        var result = await new ListMetadataUseCase(_sessions)
            .ExecuteAsync(OpenSession(), new MetadataQuery(null, null, null, 10, null), Ct);

        Assert.True(result.IsUnsupported);
    }

    [Fact]
    public async Task OpenAndCloseSession_GoThroughSessionManager()
    {
        var connectionId = Guid.NewGuid();

        var opened = await new OpenSessionUseCase(_sessions).ExecuteAsync(connectionId, null, Ct);
        var closed = await new CloseSessionUseCase(_sessions).ExecuteAsync(opened.Value.SessionId.Value, Ct);

        Assert.Equal(connectionId, Assert.Single(_sessions.Opened).Value);
        Assert.True(closed.IsSuccess);
        Assert.Empty(_sessions.Handles);
    }

    [Fact]
    public async Task OpenAndCloseSession_RejectEmptyIdentifiers()
    {
        Assert.True((await new OpenSessionUseCase(_sessions).ExecuteAsync(Guid.Empty, null, Ct)).IsFailure);
        Assert.True((await new CloseSessionUseCase(_sessions).ExecuteAsync(Guid.Empty, Ct)).IsFailure);
    }

    private ExecuteQueryUseCase RealClassifierUseCase() =>
        QueryUseCaseFactory.Create(_sessions, SqlEngine.Classifier, _limits, _time, Recorder(), Security, _audit, _preferences);

    private static Result<QueryExecutionResult> OneRow() => Result<QueryExecutionResult>.Success(new QueryExecutionResult(
        [new QueryResultSet([new ColumnDefinition("id", "INTEGER", typeof(long), false)], Rows(1, () => { }))],
        RowsAffected: null, TimeSpan.Zero, null));

    [Fact]
    public async Task Execute_Script_RunsEachStatementInOrderAndReportsEach()
    {
        var sent = new List<string>();
        _connector.OnExecute = (command, _) =>
        {
            sent.Add(command.Text);
            return Task.FromResult(OneRow());
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), "select 1; select 2 ;\n-- x\nselect 3"), null, Ct);

        Assert.Equal(["select 1", "select 2", "select 3"], sent);
        var summary = result.Value;
        Assert.True(summary.Succeeded);
        Assert.Equal([0, 1, 2], summary.Statements!.Select(x => x.Index));
        Assert.All(summary.Statements!, x => Assert.Single(x.ResultPages));
        Assert.Equal(3, summary.ResultPages.Count);
        var third = summary.Statements![2];
        Assert.Equal("select 3", "select 1; select 2 ;\n-- x\nselect 3".Substring(third.Start, third.Length));
    }

    [Fact]
    public async Task Execute_Script_StopsAtTheFirstFailure()
    {
        var sent = new List<string>();
        _connector.OnExecute = (command, _) =>
        {
            sent.Add(command.Text);
            return Task.FromResult(command.Text == "select 2"
                ? Result<QueryExecutionResult>.Failure(new Error("sql.syntax", "bad", ErrorCategory.Syntax))
                : OneRow());
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), "select 1; select 2; select 3"), null, Ct);

        Assert.Equal(["select 1", "select 2"], sent);
        var summary = result.Value;
        Assert.False(summary.Succeeded);
        Assert.Equal("sql.syntax", summary.ErrorCode);
        Assert.Equal([true, false], summary.Statements!.Select(x => x.Succeeded));
        Assert.Single(summary.ResultPages);
        var entry = Assert.Single(_history.Items);
        Assert.Equal(3, entry.StatementCount);
        Assert.Equal(QueryOutcome.Failed, entry.Outcome);
    }

    [Fact]
    public async Task Execute_Script_SumsRowsAffectedAndCapsResultSetsGlobally()
    {
        _limits = _limits with { MaxResultSets = 2 };
        _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
            [new QueryResultSet([new ColumnDefinition("id", "INTEGER", typeof(long), false)], Rows(1, () => { }))],
            RowsAffected: 4, TimeSpan.Zero, null)));

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), "select 1; select 2; select 3"), null, Ct);

        Assert.Equal(12, result.Value.RowsAffected);
        Assert.Equal(2, result.Value.ResultPages.Count);
        Assert.Empty(result.Value.Statements![2].ResultPages);
    }

    [Fact]
    public async Task Execute_ReadOnly_BlocksTheWholeScriptBeforeRunningAnything()
    {
        var calls = 0;
        _connector.OnExecute = (_, _) =>
        {
            calls++;
            return Task.FromResult(OneRow());
        };

        var result = await RealClassifierUseCase().ExecuteAsync(
            Request(OpenSession(readOnly: true), "select 1; delete from t"), null, Ct);

        Assert.Equal("query.read_only_violation", result.Error!.Code);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Execute_TSqlGoWithCount_IsRefused()
    {
        var calls = 0;
        _connector.OnExecute = (_, _) =>
        {
            calls++;
            return Task.FromResult(OneRow());
        };
        var session = _sessions.Add(new FakeConnector("sqlserver"), false, [CanExecute]).Session.Descriptor.SessionId.Value;

        var result = await QueryUseCase().ExecuteAsync(Request(session, "select 1\nGO 5"), null, Ct);

        Assert.Equal("query.batch_repeat_unsupported", result.Error!.Code);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Execute_UserCancellationBetweenStatements_ReturnsCancelled()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _connector.OnExecute = (_, _) =>
        {
            cts.Cancel();
            return Task.FromResult(OneRow());
        };

        var result = await QueryUseCase().ExecuteAsync(Request(OpenSession(), "select 1; select 2"), null, cts.Token);

        Assert.True(result.IsCancelled);
    }

    // The real connectors report a timeout as a cancelled Result; only a fake throws. The statements before it already ran.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Execute_ScriptThatTimesOutInTheMiddle_StillReportsWhatAlreadyRan(bool throws)
    {
        _connector.OnExecute = (command, token) =>
        {
            if (command.Text != "select 2")
            {
                return Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult([], 4, TimeSpan.Zero, null)));
            }

            _time.Advance(TimeSpan.FromSeconds(10));
            return throws ? throw new OperationCanceledException(token) : Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };

        var summary = (await QueryUseCase().ExecuteAsync(Request(OpenSession(), "select 1; select 2; select 3", timeout: 10), null, Ct)).Value;

        Assert.Equal((false, "query.timeout"), (summary.Succeeded, summary.ErrorCode));
        Assert.Equal([(true, null), (false, "query.timeout")], summary.Statements!.Select(s => (s.Succeeded, s.ErrorCode)));
        Assert.Equal(4, summary.RowsAffected);
        Assert.Equal(QueryOutcome.Failed, Assert.Single(_history.Items).Outcome);
    }

    [Fact]
    public async Task Execute_ClosingTheSessionWhileItRuns_ReturnsCancelled_AndStopsTheScript()
    {
        var lifetime = _sessions.Lifetime = new FakeLifetime();
        var active = 0;
        _connector.OnExecute = (_, token) =>
        {
            active = lifetime.Active;
            lifetime.Close();
            Assert.True(token.IsCancellationRequested);
            return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };
        var session = OpenSession();

        var result = await QueryUseCase().ExecuteAsync(Request(session, "select 1; select 2"), null, Ct);

        Assert.True(result.IsCancelled);
        Assert.Single(_connector.Commands);
        Assert.Equal((1, 0), (active, lifetime.Active));
        Assert.Equal(QueryOutcome.Cancelled, Assert.Single(_history.Items).Outcome);

        Assert.Equal("session.not_found", (await QueryUseCase().ExecuteAsync(Request(session), null, Ct)).Error!.Code);
        Assert.Single(_connector.Commands);
    }
}
