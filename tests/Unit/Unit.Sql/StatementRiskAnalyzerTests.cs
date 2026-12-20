using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Destructive commands and their targets, per dialect (ADR-MDA-015, RF-MDA-014).</summary>
public sealed class StatementRiskAnalyzerTests
{
    private static readonly IStatementRiskAnalyzer Analyzer =
        new ServiceCollection().AddMdaSql().BuildServiceProvider().GetRequiredService<IStatementRiskAnalyzer>();

    private static SqlRiskFacts Analyze(string connector, string sql) => Analyzer.Analyze(connector, sql);

    [Theory]
    [InlineData("sqlite", "DROP TABLE orders", "ORDERS")]
    [InlineData("postgresql", "drop table if exists public.orders cascade", "PUBLIC.ORDERS")]
    [InlineData("sqlserver", "DROP TABLE dbo.Orders", "DBO.ORDERS")]
    [InlineData("mysql", "DROP TABLE IF EXISTS orders", "ORDERS")]
    [InlineData("mariadb", "drop database shop", "SHOP")]
    [InlineData("duckdb", "DROP VIEW v", "V")]
    [InlineData("postgresql", "TRUNCATE TABLE orders", "ORDERS")]
    [InlineData("sqlserver", "truncate table dbo.log", "DBO.LOG")]
    [InlineData("mysql", "TRUNCATE orders", "ORDERS")]
    [InlineData("sqlite", "DELETE FROM orders", "ORDERS")]
    [InlineData("postgresql", "delete from sales.orders", "SALES.ORDERS")]
    [InlineData("sqlite", "UPDATE orders SET status = 'x'", "ORDERS")]
    [InlineData("sqlserver", "UPDATE dbo.Orders SET a = 1", "DBO.ORDERS")]
    [InlineData("postgresql", "ALTER TABLE orders DROP COLUMN note", "ORDERS")]
    public void Destructive_IsFound_WithItsTarget(string connector, string sql, string target)
    {
        var facts = Analyze(connector, sql);

        Assert.Equal(StatementRisk.Destructive, facts.Risk);
        Assert.Equal(target, facts.Target);
    }

    [Theory]
    [InlineData("sqlite", "DELETE FROM orders WHERE id = 1")]
    [InlineData("postgresql", "UPDATE orders SET a = 1 WHERE id IN (SELECT id FROM t)")]
    [InlineData("sqlserver", "DELETE dbo.Orders WHERE Id = 3")]
    [InlineData("mysql", "SELECT 'DROP TABLE t'")]
    [InlineData("sqlite", "SELECT 1 -- DROP TABLE t")]
    [InlineData("postgresql", "SELECT 1 /* DELETE FROM t */")]
    [InlineData("sqlite", "INSERT INTO orders VALUES (1)")]
    [InlineData("duckdb", "CREATE TABLE t (a int)")]
    [InlineData("postgresql", "ALTER TABLE orders ADD COLUMN note text")]
    [InlineData("sqlite", "SELECT * FROM orders")]
    public void SafeText_IsNotDestructive(string connector, string sql) =>
        Assert.Equal(StatementRisk.None, Analyze(connector, sql).Risk);

    [Theory]
    [InlineData("postgresql", "select 1; delete from t; select 2")]
    [InlineData("sqlite", "UPDATE a SET x = 1 WHERE y = 2; DROP TABLE b")]
    [InlineData("mysql", "SELECT 1; TRUNCATE t")]
    public void ScriptsTakeTheWorstStatement(string connector, string sql) =>
        Assert.Equal(StatementRisk.Destructive, Analyze(connector, sql).Risk);

    [Fact]
    public void Script_NamesTheTargetOfTheDestructiveStatement()
    {
        var facts = Analyze("sqlite", "UPDATE a SET x = 1 WHERE y = 2; DROP TABLE b");

        Assert.Equal("B", facts.Target);
    }

    [Theory]
    [InlineData("SELECT 1 DROP TABLE t", "T")]
    [InlineData("SELECT 1\nTRUNCATE TABLE dbo.t", "DBO.T")]
    public void TSql_OptionalSemicolon_DoesNotHideDestructiveStatements(string sql, string target)
    {
        var facts = Analyze("sqlserver", sql);

        Assert.Equal(StatementRisk.Destructive, facts.Risk);
        Assert.Equal(target, facts.Target);
    }

    [Fact]
    public void TSql_DeleteWithoutWhereAfterAnotherStatement_IsDestructive() =>
        Assert.Equal(StatementRisk.Destructive, Analyze("sqlserver", "SELECT 1 DELETE FROM t").Risk);

    [Theory]
    [InlineData("sqlserver", "GO\nDROP TABLE t")]
    public void GoBatchSeparator_DoesNotHideTheNextBatch(string connector, string sql) =>
        Assert.Equal(StatementRisk.Destructive, Analyze(connector, sql).Risk);

    [Fact]
    public void QuotedTarget_IsStillDestructive_WithoutAName() =>
        Assert.Equal(StatementRisk.Destructive, Analyze("postgresql", "DROP TABLE \"My Orders\"").Risk);

    [Fact]
    public void MySqlBackslashAmbiguity_KeepsTheWorseReading()
    {
        // With NO_BACKSLASH_ESCAPES the quote ends at the backslash and the DROP is real code.
        var facts = Analyze("mysql", "SELECT 'a\\'; DROP TABLE t; --'");

        Assert.Equal(StatementRisk.Destructive, facts.Risk);
    }

    [Fact]
    public void UnfinishedText_FindsNothingToBlame_ButTheIntentStaysUnknown() =>
        Assert.Equal(StatementRisk.None, Analyze("sqlite", "SELECT 'oops").Risk);
}
