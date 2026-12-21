using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Which results lead back to one table that can be edited (ADR-MDA-021).</summary>
public sealed class SimpleSelectAnalyzerTests
{
    private static readonly ISimpleSelectAnalyzer Analyzer =
        new ServiceCollection().AddMdaSql().BuildServiceProvider().GetRequiredService<ISimpleSelectAnalyzer>();

    [Theory]
    [InlineData("sqlite", "select * from orders", null, "ORDERS")]
    [InlineData("postgresql", "SELECT id, name FROM public.orders WHERE id > 3 ORDER BY id LIMIT 10;", "PUBLIC", "ORDERS")]
    [InlineData("sqlserver", "select a, b from dbo.items", "DBO", "ITEMS")]
    [InlineData("mysql", "SELECT o.id FROM shop.orders WHERE x = 'a'", "SHOP", "ORDERS")]
    [InlineData("duckdb", "select * from t -- comment", null, "T")]
    public void ASimpleSelect_NamesItsTable(string connector, string sql, string? schema, string table) =>
        Assert.Equal(new SimpleSelectSource(schema, table), Analyzer.Analyze(connector, sql));

    [Theory]
    [InlineData("select * from a join b on a.id = b.id")]
    [InlineData("select * from a, b")]
    [InlineData("select count(*) from a")]
    [InlineData("select * from (select 1) x")]
    [InlineData("select * from a group by x")]
    [InlineData("select distinct x from a")]
    [InlineData("select * from a union select * from b")]
    [InlineData("with c as (select 1) select * from c")]
    [InlineData("select * from \"a\"")]
    [InlineData("select 1")]
    [InlineData("select * from a; select * from b")]
    [InlineData("select * from a x")]
    [InlineData("select x as y from a")]
    [InlineData("delete from a")]
    [InlineData("select * into b from a")]
    public void Anything_ElseIsNone(string sql)
    {
        foreach (var connector in new[] { "sqlite", "postgresql", "sqlserver", "mysql", "mariadb", "duckdb" })
        {
            Assert.Null(Analyzer.Analyze(connector, sql));
        }
    }
}
