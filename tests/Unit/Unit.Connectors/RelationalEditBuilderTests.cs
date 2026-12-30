using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The edit commands of a table, per dialect (RF-MDA-031, ADR-MDA-018).</summary>
public sealed class RelationalEditBuilderTests
{
    private static string Table(params string[] parts) => RelationalObjectId.Create(DatabaseObjectKind.Table, parts).Value;

    private static DataEditTarget Target(params string[] key) =>
        new(Table("dbo", "it\"ems"), ["id", "tenant", "na\"me", "price"], key.Length == 0 ? ["id"] : key);

    [Fact]
    public void Update_UsesParametersEverywhere_AndTheKeyInTheWhere()
    {
        var result = new RelationalEditBuilder(BrowseDialect.PostgreSql).BuildUpdate(
            Target(), [new EditValue("na\"me", "x'; DROP TABLE t;--"), new EditValue("price", 10.5m)], [7L]);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("UPDATE \"dbo\".\"it\"\"ems\" SET \"na\"\"me\" = @p0, \"price\" = @p1 WHERE \"id\" = @p2", result.Value.Text);
        Assert.Equal("x'; DROP TABLE t;--", result.Value.Parameters["p0"]);
        Assert.Equal(10.5m, result.Value.Parameters["p1"]);
        Assert.Equal(7L, result.Value.Parameters["p2"]);
        Assert.False(result.Value.IsReadOnlyIntent);
    }

    [Theory]
    [InlineData(2_000, 4, 500)]
    [InlineData(2_000, 1, 1_000)]
    [InlineData(2_000, 3_000, 1)]
    public void SqlServer_KeepsTheBatchWithinItsParameterAndRowLimits(int _, int columns, int rows) =>
        Assert.Equal(rows, new RelationalEditBuilder(BrowseDialect.SqlServer).MaxRowsPerInsert(columns));

    [Fact]
    public void Batch_IsOneInsertWithOneParameterPerValue()
    {
        var builder = new RelationalEditBuilder(BrowseDialect.PostgreSql);

        var result = builder.BuildInsertBatch(Target(), ["id", "na\"me"], [[1L, "a"], [2L, null], [3L, "c"]]);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal("INSERT INTO \"dbo\".\"it\"\"ems\" (\"id\", \"na\"\"me\") VALUES (@p0, @p1), (@p2, @p3), (@p4, @p5)", result.Value.Text);
        Assert.Equal(6, result.Value.Parameters.Count);
        Assert.Null(result.Value.Parameters["p3"]);
    }

    [Fact]
    public void Batch_RefusesTooManyRowsUnknownColumnsAndRaggedRows()
    {
        var builder = new RelationalEditBuilder(BrowseDialect.SqlServer);
        var many = Enumerable.Range(0, builder.MaxRowsPerInsert(2) + 1).Select(i => (IReadOnlyList<object?>)[(long)i, "x"]).ToArray();

        Assert.Equal("edit.batch_invalid", builder.BuildInsertBatch(Target(), ["id", "tenant"], many).Error!.Code);
        Assert.Equal("edit.column_unknown", builder.BuildInsertBatch(Target(), ["nope"], [[1L]]).Error!.Code);
        Assert.Equal("edit.batch_invalid", builder.BuildInsertBatch(Target(), ["id", "tenant"], [[1L]]).Error!.Code);
        Assert.Equal("edit.batch_invalid", builder.BuildInsertBatch(Target(), ["id"], []).Error!.Code);
    }

    [Fact]
    public void CompositeKey_IsAnAndOfEveryKeyColumn()
    {
        var result = new RelationalEditBuilder(BrowseDialect.SqlServer).BuildDelete(
            new DataEditTarget(Table("dbo", "t"), ["a", "b", "c"], ["a", "b"]), [1L, "x"]);

        Assert.Equal("DELETE FROM [dbo].[t] WHERE [a] = @p0 AND [b] = @p1", result.Value.Text);
    }

    [Fact]
    public void Insert_NamesOnlyTheGivenColumns()
    {
        var result = new RelationalEditBuilder(BrowseDialect.MySql).BuildInsert(Target(), [new EditValue("na\"me", "a"), new EditValue("price", null)]);

        Assert.Equal("INSERT INTO `dbo`.`it\"ems` (`na\"me`, `price`) VALUES (@p0, @p1)", result.Value.Text);
        Assert.Null(result.Value.Parameters["p1"]);
    }

    [Fact]
    public void ParameterPrefix_FollowsTheDialect()
    {
        var result = new RelationalEditBuilder(BrowseDialect.DuckDb).BuildDelete(Target(), [1L]);

        Assert.Equal("DELETE FROM \"dbo\".\"it\"\"ems\" WHERE \"id\" = $p0", result.Value.Text);
        Assert.Equal(1L, result.Value.Parameters["p0"]);
    }

    [Fact]
    public void CanCompare_LeavesOutTheTypesWithoutEquality()
    {
        Assert.False(new RelationalEditBuilder(BrowseDialect.SqlServer).CanCompare("text"));
        Assert.True(new RelationalEditBuilder(BrowseDialect.SqlServer).CanCompare("money"));
        Assert.False(new RelationalEditBuilder(BrowseDialect.PostgreSql).CanCompare("money"));
        Assert.True(new RelationalEditBuilder(BrowseDialect.PostgreSql).CanCompare("text"));
        Assert.False(new RelationalEditBuilder(BrowseDialect.Oracle).CanCompare("LONG"));
    }

    [Fact]
    public void Refuses_Views_UnknownColumns_KeyChanges_AndMismatchedKeys()
    {
        var builder = new RelationalEditBuilder(BrowseDialect.Sqlite);
        var view = new DataEditTarget(RelationalObjectId.Create(DatabaseObjectKind.View, "main", "v").Value, ["id"], ["id"]);

        Assert.Equal("edit.object_invalid", builder.BuildDelete(view, [1L]).Error!.Code);
        Assert.Equal("edit.column_unknown", builder.BuildUpdate(Target(), [new EditValue("evil", 1)], [1L]).Error!.Code);
        Assert.Contains("SET \"id\" = ", builder.BuildUpdate(Target(), [new EditValue("id", 2L)], [1L]).Value.Text, StringComparison.Ordinal);
        Assert.Equal("edit.key_invalid", builder.BuildDelete(Target("id", "tenant"), [1L]).Error!.Code);
        Assert.Equal("edit.nothing_to_update", builder.BuildUpdate(Target(), [], [1L]).Error!.Code);
        Assert.Equal("edit.empty_insert", builder.BuildInsert(Target(), []).Error!.Code);
        Assert.Equal("edit.object_invalid", builder.BuildInsert(new DataEditTarget("garbage", ["a"], ["a"]), [new EditValue("a", 1)]).Error!.Code);
    }

    [Fact]
    public void Insert_MayNameTheKeyColumn()
    {
        var result = new RelationalEditBuilder(BrowseDialect.Sqlite).BuildInsert(Target(), [new EditValue("id", 9L)]);

        Assert.True(result.IsSuccess);
    }
}
