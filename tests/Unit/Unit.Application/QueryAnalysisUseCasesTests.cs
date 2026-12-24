using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Costly statements, plans and index findings (RF-MDA-052, ADR-MDA-044).</summary>
public sealed class QueryAnalysisUseCasesTests
{
    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly StubMonitoring _monitoring = new();

    public QueryAnalysisUseCasesTests()
    {
        _connector.Monitoring = _monitoring;
        _connector.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(Answer(command)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static QueryExecutionResult Answer(DatabaseCommand command)
    {
        if (command.Text == "top")
        {
            return Set(["query_text", "calls", "total_ms", "mean_ms", "row_count"], new object?[] { "select * from t where a = $1", 10L, 250.5, 25.05, 100L });
        }

        if (command.Text == "indexes")
        {
            return Set(["kind", "object_name", "detail", "evidence"], new object?[] { "unused", "public.ix_a", "on t", 0.0 });
        }

        if (command.Text.StartsWith("plan:", StringComparison.Ordinal))
        {
            return Set(["QUERY PLAN"], new object?[] { "Seq Scan on t" }, new object?[] { "  Filter: (a = 1)" });
        }

        return new QueryExecutionResult([], 0, TimeSpan.Zero, null);
    }

    private static QueryExecutionResult Set(string[] columns, params object?[][] rows) => new(
        [new QueryResultSet(columns.Select(c => new ColumnDefinition(c, "text", typeof(object), true)).ToArray(), ToAsync(rows))], null, TimeSpan.Zero, null);

    private static async IAsyncEnumerable<IReadOnlyList<object?>> ToAsync(object?[][] rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask;
    }

    private QueryAnalysisUseCases UseCases() => new(_sessions, SqlEngine.Splitter, SqlEngine.Dialects, _time);

    private Guid Open() => _sessions.Add(_connector).Session.Descriptor.SessionId.Value;

    [Fact]
    public async Task TopQueries_AreCumulative_AndKeepTheServersNumbers()
    {
        var result = (await UseCases().ListTopQueriesAsync(Open(), Ct)).Value;

        var top = Assert.Single(result.Items);
        Assert.Equal(MonitorGranularity.Cumulative, result.Granularity);
        Assert.Equal((10L, 250.5, 100L), (top.Calls, top.TotalMilliseconds, top.Rows));
    }

    [Fact]
    public async Task Explain_SendsSetupPlanAndCleanup_AndReturnsTheLines()
    {
        var result = (await UseCases().ExplainAsync(new ExplainRequest(Open(), "select * from t where a = 1;"), Ct)).Value;

        Assert.Equal(["Seq Scan on t", "  Filter: (a = 1)"], result.Lines);
        Assert.Equal(["plan-on", "plan: select * from t where a = 1", "plan-off"], _connector.Commands.Select(c => c.Text));
    }

    [Fact]
    public async Task Explain_ShowsTheLastSet_AndSaysWhenThePlanWasCut()
    {
        // SQL Server answers with the statement first and the plan after it.
        var plan = Set(["StmtText"], [.. Enumerable.Range(0, 5_001).Select(i => new object?[] { $"line {i}" })]);
        _connector.OnExecute = (command, _) => Task.FromResult(Result<QueryExecutionResult>.Success(
            command.Text.StartsWith("plan:", StringComparison.Ordinal)
                ? new QueryExecutionResult([.. Set(["StmtText"], ["select 1"]).ResultSets, .. plan.ResultSets], 0, TimeSpan.Zero, null)
                : Answer(command)));

        var result = (await UseCases().ExplainAsync(new ExplainRequest(Open(), "select 1"), Ct)).Value;

        Assert.Equal(("line 0", 5_000, true), (result.Lines[0], result.Lines.Count, result.Truncated));
    }

    [Fact]
    public async Task Explain_SendsTheCleanupEvenWhenThePlanFails()
    {
        _connector.OnExecute = (command, _) => Task.FromResult(command.Text.StartsWith("plan:", StringComparison.Ordinal)
            ? Result<QueryExecutionResult>.Failure(Error.Validation("x.bad", "bad"))
            : Result<QueryExecutionResult>.Success(Answer(command)));

        var result = await UseCases().ExplainAsync(new ExplainRequest(Open(), "select 1"), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("plan-off", _connector.Commands[^1].Text);
    }

    [Theory]
    [InlineData("select 1; delete from t")]
    [InlineData("")]
    [InlineData("select 'open")]
    public async Task Explain_RefusesAnythingButOneCompleteStatement(string text)
    {
        var result = await UseCases().ExplainAsync(new ExplainRequest(Open(), text), Ct);

        Assert.Equal("monitor.plan_single_statement", result.Error!.Code);
        Assert.Empty(_connector.Commands);
    }

    [Fact]
    public async Task IndexFindings_AreUnsupportedWhereTheServerGivesNoEvidence()
    {
        var session = Open();
        Assert.Equal("unused", Assert.Single((await UseCases().ListIndexFindingsAsync(session, Ct)).Value.Items).Kind);

        _monitoring.HasIndexFindings = false;
        Assert.Equal("monitor.unsupported", (await UseCases().ListIndexFindingsAsync(session, Ct)).Error!.Code);
    }
}
