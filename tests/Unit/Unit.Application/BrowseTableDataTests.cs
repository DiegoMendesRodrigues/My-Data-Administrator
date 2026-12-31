using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>Opening a table as a grid (RF-MDA-030, ADR-MDA-017).</summary>
public sealed class BrowseTableDataTests
{
    private static readonly CapabilityDescriptor Browse = new(CapabilityKeys.DataBrowse, CapabilityState.Complete);

    private readonly FakeConnector _connector = new();
    private readonly FakeSessionManager _sessions = new();
    private readonly FixedStatementClassifier _classifier = new();
    private readonly FakeTimeProvider _time = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrowseTableDataUseCase UseCase() => new(_sessions, _classifier, new QueryExecutionLimits(), _time);

    private Guid Open(params CapabilityDescriptor[] capabilities) =>
        _sessions.Add(_connector, false, capabilities.Length == 0 ? [Browse] : capabilities).Session.Descriptor.SessionId.Value;

    private static DatabaseObject Column(string name, string type, bool key = false) =>
        new($"column/main/t/{name}", name, DatabaseObjectKind.Column, "table/main/t", null, type, null, key, type, new Dictionary<string, string?>());

    private static BrowseTableRequest Request(
        Guid session, IReadOnlyList<BrowseFilterDto>? filters = null, IReadOnlyList<BrowseSort>? sort = null, int pageSize = 2,
        IReadOnlyList<BrowseColumnDto>? columns = null) =>
        new(session, "table/main/t", columns, sort ?? [], filters ?? [], pageSize, null, 0);

    private void GivenRows(int count) => _connector.OnExecute = (_, _) => Task.FromResult(Result<QueryExecutionResult>.Success(new QueryExecutionResult(
        [new QueryResultSet([new ColumnDefinition("id", "INTEGER", typeof(long), false), new ColumnDefinition("name", "TEXT", typeof(string), true)], Generate(count))],
        null, TimeSpan.Zero, null)));

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Generate(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await Task.Yield();
            yield return [(long)i, $"row {i}"];
        }
    }

    private void GivenColumns() => _connector.Objects = [Column("id", "INTEGER", key: true), Column("name", "VARCHAR(20)")];

    [Fact]
    public async Task FirstPage_LoadsTheColumns_AndReportsMoreRowsAndTheNextKey()
    {
        GivenColumns();
        GivenRows(3);
        var session = Open();

        var result = await UseCase().ExecuteAsync(Request(session), Ct);

        var page = result.Value;
        Assert.Equal(["id", "name"], page.Columns.Select(c => c.Name));
        Assert.Equal(BrowseValueKind.Integer, page.Columns[0].Kind);
        Assert.Equal(BrowseValueKind.Text, page.Columns[1].Kind);
        Assert.Equal(2, page.Page.Rows.Count);
        Assert.True(page.Page.HasMoreRows);
        Assert.True(page.UsesKeyset);
        Assert.Equal([2L], page.NextKey);
        Assert.True(page.IsOrderDeterministic);
        Assert.Equal(2, _connector.LastBrowseQuery!.PageSize);
    }

    [Fact]
    public async Task LastPage_HasNoMoreRowsAndNoKey()
    {
        GivenColumns();
        GivenRows(2);

        var page = (await UseCase().ExecuteAsync(Request(Open()), Ct)).Value;

        Assert.False(page.Page.HasMoreRows);
        Assert.Null(page.NextKey);
    }

    [Fact]
    public async Task Sorted_UsesOffsetPaging_AndNoKey()
    {
        GivenColumns();
        GivenRows(3);

        var page = (await UseCase().ExecuteAsync(Request(Open(), sort: [new BrowseSort("name", true)]), Ct)).Value;

        Assert.False(page.UsesKeyset);
        Assert.Null(page.NextKey);
        Assert.True(page.IsOrderDeterministic);
    }

    [Fact]
    public async Task WithoutKeyOrSort_TheOrderIsReportedAsNotDeterministic()
    {
        _connector.Objects = [Column("name", "TEXT")];
        GivenRows(1);

        var page = (await UseCase().ExecuteAsync(Request(Open()), Ct)).Value;

        Assert.False(page.IsOrderDeterministic);
    }

    [Theory]
    [InlineData("point", BrowseValueKind.Other)]
    [InlineData("multipoint", BrowseValueKind.Other)]
    [InlineData("linestring", BrowseValueKind.Other)]
    [InlineData("multilinestring", BrowseValueKind.Other)]
    [InlineData("polygon", BrowseValueKind.Other)]
    [InlineData("geomcollection", BrowseValueKind.Other)]
    [InlineData("geometry(Point,4326)", BrowseValueKind.Other)]
    [InlineData("public.geography(LineString,4326)", BrowseValueKind.Other)]
    [InlineData("point[]", BrowseValueKind.Other)]
    [InlineData("POINT_2D", BrowseValueKind.Other)]
    [InlineData("int", BrowseValueKind.Integer)]
    [InlineData("bigint", BrowseValueKind.Integer)]
    [InlineData("varchar(20)", BrowseValueKind.Text)]
    [InlineData("enum('interno','externo')", BrowseValueKind.Text)]
    [InlineData("set('date','boolean')", BrowseValueKind.Text)]
    [InlineData("BINARY_DOUBLE", BrowseValueKind.Decimal)]
    [InlineData("BINARY_FLOAT", BrowseValueKind.Decimal)]
    [InlineData("varbinary(16)", BrowseValueKind.Binary)]
    [InlineData("NUMBER(10,2)", BrowseValueKind.Decimal)]
    [InlineData("NUMBER", BrowseValueKind.Decimal)]
    [InlineData("interval day to second", BrowseValueKind.Other)]
    [InlineData("tinyint(1)", BrowseValueKind.Boolean)]
    [InlineData("tinyint(4)", BrowseValueKind.Integer)]
    [InlineData("", BrowseValueKind.Other)]
    public void TheKindOfAColumn_ComesFromItsType(string type, BrowseValueKind expected) =>
        Assert.Equal(expected, BrowseTableDataUseCase.KindOf(Column("c", type)));

    [Fact]
    public async Task FilterValues_AreConvertedToTheKindOfTheColumn_OrRefused()
    {
        GivenColumns();
        GivenRows(1);
        var session = Open();

        var ok = await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("id", BrowseOperator.Greater, "12")]), Ct);
        Assert.True(ok.IsSuccess);
        var filter = Assert.Single(_connector.LastBrowseQuery!.Filters);
        Assert.Equal(12L, filter.Value);

        var bad = await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("id", BrowseOperator.Equals, "12; drop table t")]), Ct);
        Assert.Equal("browse.filter_value_invalid", bad.Error!.Code);

        var text = await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("name", BrowseOperator.Contains, "50%")]), Ct);
        Assert.True(text.IsSuccess);
        Assert.Equal("50%", _connector.LastBrowseQuery!.Filters[0].Value);
    }

    [Fact]
    public async Task UnknownFilterColumn_IsRefused_BeforeAnyCommandIsBuilt()
    {
        GivenColumns();
        var session = Open();

        var result = await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("nope", BrowseOperator.IsNull, null)]), Ct);

        Assert.Equal("browse.column_unknown", result.Error!.Code);
        Assert.Null(_connector.LastBrowseQuery);
    }

    [Fact]
    public async Task WithoutTheCapability_NothingRuns()
    {
        GivenColumns();
        var session = Open(new CapabilityDescriptor(CapabilityKeys.QueryExecute, CapabilityState.Complete));

        var result = await UseCase().ExecuteAsync(Request(session), Ct);

        Assert.True(result.IsUnsupported);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task GeneratedTextThatIsNotARead_IsNeverRun()
    {
        GivenColumns();
        _connector.BrowseText = "delete from t";
        _classifier.Intent = StatementIntent.Write;

        var result = await UseCase().ExecuteAsync(Request(Open()), Ct);

        Assert.Equal("browse.generated_not_read", result.Error!.Code);
        Assert.Null(_connector.LastCommand);
    }

    [Fact]
    public async Task BadRequests_AndUnknownSessions_AreRefused()
    {
        GivenColumns();
        var session = Open();

        Assert.Equal("browse.page_invalid", (await UseCase().ExecuteAsync(Request(session, pageSize: 0), Ct)).Error!.Code);
        Assert.Equal("browse.page_invalid", (await UseCase().ExecuteAsync(Request(session, pageSize: BrowseTableDataUseCase.MaxPageSize + 1), Ct)).Error!.Code);
        Assert.True((await UseCase().ExecuteAsync(Request(Guid.NewGuid()), Ct)).IsFailure);
    }

    [Fact]
    public async Task Cancellation_IsACancelledResult()
    {
        GivenColumns();
        var session = Open();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _connector.OnExecute = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Result<QueryExecutionResult>.Cancelled());
        };

        var result = await UseCase().ExecuteAsync(Request(session), cts.Token);

        Assert.True(result.IsCancelled);
    }

    [Fact]
    public async Task ADateFilterWithAnOffset_KeepsTheMoment_WhateverTheTimeZoneOfTheComputer()
    {
        _connector.Objects = [Column("id", "INTEGER", key: true), Column("at", "TIMESTAMP")];
        GivenRows(1);
        var session = Open();

        Assert.True((await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("at", BrowseOperator.Greater, "2026-12-20 08:30:00+02:00")]), Ct)).IsSuccess);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.FromHours(2)), Assert.IsType<DateTimeOffset>(_connector.LastBrowseQuery!.Filters[0].Value));

        Assert.True((await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("at", BrowseOperator.Greater, "2026-12-20 08:30:00")]), Ct)).IsSuccess);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 30, 0), _connector.LastBrowseQuery!.Filters[0].Value);

        Assert.Equal("browse.filter_value_invalid", (await UseCase().ExecuteAsync(Request(session, [new BrowseFilterDto("at", BrowseOperator.Equals, "ontem")]), Ct)).Error!.Code);
    }
}
