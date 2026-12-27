using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The paged read of a table, per dialect (RF-MDA-030, EAS §10.2, ADR-MDA-017).</summary>
public sealed class RelationalBrowseBuilderTests
{
    private static readonly BrowseColumn Id = new("id", true, BrowseValueKind.Integer);
    private static readonly BrowseColumn Name = new("na\"me", false, BrowseValueKind.Text);
    private static readonly BrowseColumn[] Columns = [Id, Name];

    private static string Table(params string[] parts) => RelationalObjectId.Create(DatabaseObjectKind.Table, parts).Value;

    private static DatabaseCommand Build(
        BrowseDialect dialect, string objectId, IReadOnlyList<BrowseSort>? sort = null, IReadOnlyList<BrowseFilter>? filters = null,
        IReadOnlyList<object?>? after = null, int offset = 0, IReadOnlyList<BrowseColumn>? columns = null)
    {
        var result = new RelationalBrowseBuilder(dialect).BuildPageCommand(
            new DataPageQuery(objectId, columns ?? Columns, sort ?? [], filters ?? [], 100, after, offset));
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.True(result.Value.IsReadOnlyIntent);
        return result.Value;
    }

    [Fact]
    public void RowsByKey_UseParameters_ForOneAndForSeveralColumns()
    {
        var builder = new RelationalBrowseBuilder(BrowseDialect.PostgreSql);

        var single = builder.BuildRowsByKeyCommand(new DataKeyQuery(Table("public", "t"), ["id", "na\"me"], ["id"], [[1], [2]]));
        var composite = builder.BuildRowsByKeyCommand(new DataKeyQuery(Table("public", "t"), ["a", "b"], ["a", "b"], [["x'", 1], ["y", 2]]));

        Assert.Equal("SELECT \"id\", \"na\"\"me\" FROM \"public\".\"t\" WHERE \"id\" IN (@p0, @p1)", single.Value.Text);
        Assert.True(single.Value.IsReadOnlyIntent);
        Assert.Contains("(\"a\" = @p0 AND \"b\" = @p1) OR (\"a\" = @p2 AND \"b\" = @p3)", composite.Value.Text, StringComparison.Ordinal);
        Assert.Equal(["x'", 1, "y", 2], composite.Value.Parameters.Values);
    }

    [Fact]
    public void FirstPage_FollowsThePrimaryKey_AndReadsOneRowMore()
    {
        var command = Build(BrowseDialect.PostgreSql, Table("public", "items"));

        Assert.Equal("SELECT \"id\", \"na\"\"me\" FROM \"public\".\"items\" ORDER BY \"id\" LIMIT 101", command.Text);
        Assert.Empty(command.Parameters);
    }

    [Fact]
    public void SqlServer_UsesOffsetFetch_AndBrackets()
    {
        var command = Build(BrowseDialect.SqlServer, Table("dbo", "it]ems"));

        Assert.Equal("SELECT [id], [na\"me] FROM [dbo].[it]]ems] ORDER BY [id] OFFSET 0 ROWS FETCH NEXT 101 ROWS ONLY", command.Text);
    }

    [Fact]
    public void SqlServer_WithoutAnyOrder_StillSatisfiesOffsetFetch()
    {
        var command = Build(BrowseDialect.SqlServer, Table("dbo", "t"), columns: [Name]);

        Assert.Contains("ORDER BY (SELECT NULL) OFFSET 0 ROWS", command.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_UsesBackticks_AndDuckDbBindsDollarNames()
    {
        Assert.Equal("SELECT `id`, `na\"me` FROM `shop`.`items` ORDER BY `id` LIMIT 101", Build(BrowseDialect.MySql, Table("shop", "items")).Text);

        var duck = Build(BrowseDialect.DuckDb, Table("db", "main", "t"), after: [5]);
        Assert.Contains("WHERE \"id\" > $p0", duck.Text, StringComparison.Ordinal);
        Assert.Equal(5, duck.Parameters["p0"]);
    }

    [Fact]
    public void CompositeKey_UsesTheExpandedComparison_NotARowValue()
    {
        var columns = new BrowseColumn[] { new("a", true, BrowseValueKind.Integer), new("b", true, BrowseValueKind.Integer), new("c", false, BrowseValueKind.Text) };

        var command = Build(BrowseDialect.SqlServer, Table("dbo", "t"), after: [1, 2], columns: columns);

        Assert.Contains("WHERE ([a] > @p0 OR ([a] = @p1 AND [b] > @p2)) ORDER BY [a], [b]", command.Text, StringComparison.Ordinal);
        Assert.Equal([1, 1, 2], command.Parameters.Values);
    }

    [Fact]
    public void SortedByAnotherColumn_UsesOffset_WithTheKeyAsTieBreaker()
    {
        var command = Build(BrowseDialect.Sqlite, Table("main", "t"), sort: [new BrowseSort("na\"me", true)], offset: 200);

        Assert.EndsWith("ORDER BY \"na\"\"me\" DESC, \"id\" LIMIT 101 OFFSET 200", command.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutKeyOrSort_ThereIsNoOrderBy()
    {
        var command = Build(BrowseDialect.PostgreSql, Table("public", "t"), columns: [Name]);

        Assert.DoesNotContain("ORDER BY", command.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Filters_AreParameters_AndLikeIsEscaped()
    {
        var command = Build(
            BrowseDialect.SqlServer,
            Table("dbo", "t"),
            filters:
            [
                new BrowseFilter("na\"me", BrowseOperator.Contains, "50%_[x]!"),
                new BrowseFilter("id", BrowseOperator.GreaterOrEqual, 7L),
                new BrowseFilter("na\"me", BrowseOperator.IsNull, null),
            ]);

        Assert.Contains("CAST([na\"me] AS nvarchar(max)) LIKE @p0 ESCAPE '!' AND [id] >= @p1 AND [na\"me] IS NULL", command.Text, StringComparison.Ordinal);
        Assert.Equal("%50!%!_![x]!!%", command.Parameters["p0"]);
        Assert.Equal(7L, command.Parameters["p1"]);
        Assert.DoesNotContain("50%", command.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void DataSearch_IgnoresCaseOnBothSides_AsEachDialectNeeds()
    {
        static string Search(BrowseDialect dialect, string objectId) => new RelationalBrowseBuilder(dialect)
            .BuildSearchCommand(new DataSearchQuery(objectId, Columns, [], ["na\"me"], "Barros", 10)).Value.Text;

        Assert.Contains("LOWER(\"na\"\"me\") LIKE LOWER(@p", Search(BrowseDialect.PostgreSql, Table("public", "t")), StringComparison.Ordinal);

        // LOWER of SQL Server refuses the old text type; a bare parameter has no type in Firebird.
        Assert.Contains("LOWER(CAST([na\"me] AS nvarchar(max))) LIKE LOWER(@p", Search(BrowseDialect.SqlServer, Table("dbo", "t")), StringComparison.Ordinal);
        Assert.Contains("LOWER(CAST(@p0 AS VARCHAR(2000)))", Search(BrowseDialect.Firebird, Table("main", "t")), StringComparison.Ordinal);
    }

    [Fact]
    public void Brackets_AreOnlyEscapedWhereTheyArePatternCharacters()
    {
        var filter = new BrowseFilter("na\"me", BrowseOperator.StartsWith, "[a");

        Assert.Equal("![a%", Build(BrowseDialect.SqlServer, Table("dbo", "t"), filters: [filter]).Parameters["p0"]);
        Assert.Equal("[a%", Build(BrowseDialect.PostgreSql, Table("public", "t"), filters: [filter]).Parameters["p0"]);
    }

    [Fact]
    public void ColumnsOfAnUnknownKind_AreComparedAsText()
    {
        var other = new BrowseColumn("v", false, BrowseValueKind.Other);

        var command = Build(BrowseDialect.PostgreSql, Table("public", "t"), columns: [Id, other], filters: [new BrowseFilter("v", BrowseOperator.Equals, 5)]);

        Assert.Contains("CAST(\"v\" AS text) = @p0", command.Text, StringComparison.Ordinal);
        Assert.Equal("5", command.Parameters["p0"]);
    }

    [Theory]
    [InlineData("procedure/dbo/p")]
    [InlineData("not an id")]
    [InlineData("")]
    public void OnlyTablesAndViews_AreAccepted(string objectId)
    {
        var result = new RelationalBrowseBuilder(BrowseDialect.PostgreSql).BuildPageCommand(new DataPageQuery(objectId, Columns, [], [], 10, null, 0));

        Assert.True(result.IsFailure);
        Assert.Equal("browse.object_invalid", result.Error!.Code);
    }

    [Fact]
    public void UnknownColumns_BadKeysAndBinaryComparisons_AreRefused()
    {
        var builder = new RelationalBrowseBuilder(BrowseDialect.PostgreSql);
        var table = Table("public", "t");
        var bytes = new BrowseColumn("b", false, BrowseValueKind.Binary);

        Assert.Equal("browse.column_unknown", builder.BuildPageCommand(new DataPageQuery(table, Columns, [new BrowseSort("nope", false)], [], 10, null, 0)).Error!.Code);
        Assert.Equal("browse.column_unknown", builder.BuildPageCommand(new DataPageQuery(table, Columns, [], [new BrowseFilter("x\"; drop table t; --", BrowseOperator.IsNull, null)], 10, null, 0)).Error!.Code);
        Assert.Equal("browse.page_invalid", builder.BuildPageCommand(new DataPageQuery(table, Columns, [], [], 10, [1, 2], 0)).Error!.Code);
        Assert.Equal("browse.page_invalid", builder.BuildPageCommand(new DataPageQuery(table, Columns, [new BrowseSort("id", false)], [], 10, [1], 0)).Error!.Code);
        Assert.Equal("browse.filter_value_invalid", builder.BuildPageCommand(new DataPageQuery(table, [Id, bytes], [], [new BrowseFilter("b", BrowseOperator.Equals, "x")], 10, null, 0)).Error!.Code);
        Assert.Equal("browse.page_invalid", builder.BuildPageCommand(new DataPageQuery(table, Columns, [], [], 0, null, 0)).Error!.Code);
    }
}
