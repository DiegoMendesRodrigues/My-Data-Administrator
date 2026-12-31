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

    // The WHERE of a subquery, or of another statement of the same text, does not limit the rows.
    [Theory]
    [InlineData("sqlite", "UPDATE t SET a = (SELECT b FROM u WHERE u.id = 1)", "T")]
    [InlineData("sqlite", "DELETE FROM t RETURNING (SELECT 1 WHERE 1 = 1)", "T")]
    [InlineData("postgresql", "WITH x AS (SELECT 1 WHERE true) DELETE FROM t", "T")]
    [InlineData("postgresql", "WITH x AS (DELETE FROM t RETURNING *) SELECT * FROM x WHERE a = 1", "T")]
    [InlineData("postgresql", "EXPLAIN ANALYZE DELETE FROM t", "T")]
    [InlineData("oracle", "BEGIN DELETE FROM a WHERE x = 1; DELETE FROM t; END;", "T")]
    [InlineData("oracle", "BEGIN IF 1 = 1 THEN UPDATE t SET a = 1; END IF; END;", "T")]
    [InlineData("sqlserver", "DELETE FROM a WHERE x = 1 DELETE FROM t", "T")]
    [InlineData("sqlserver", "UPDATE a SET x = 1 WHERE y = 2 DROP TABLE t", "T")]
    [InlineData("sqlserver", "SELECT 1 FROM a WHERE x = 1 DELETE FROM t", "T")]
    [InlineData("sqlserver", "DELETE FROM t SELECT 1 FROM a WHERE x = 1", "T")]
    [InlineData("sqlserver", "SET NOCOUNT ON DELETE FROM t", "T")]
    public void WhereOfAnotherPartOfTheText_DoesNotCount(string connector, string sql, string target)
    {
        var facts = Analyze(connector, sql);

        Assert.Equal(StatementRisk.Destructive, facts.Risk);
        Assert.Equal(target, facts.Target);
    }

    [Theory]
    [InlineData("sqlite", "UPDATE t SET a = CASE WHEN b = 1 THEN 2 ELSE 3 END WHERE id = 1")]
    [InlineData("sqlite", "CREATE TRIGGER g AFTER INSERT ON t BEGIN DELETE FROM u; END")]
    [InlineData("postgresql", "SELECT * FROM t FOR UPDATE NOWAIT")]
    [InlineData("postgresql", "GRANT SELECT, DELETE ON t TO u")]
    [InlineData("mysql", "INSERT INTO t VALUES (1) ON DUPLICATE KEY UPDATE a = 1")]
    [InlineData("sqlserver", "CREATE TABLE t (a int REFERENCES u (a) ON DELETE CASCADE ON UPDATE NO ACTION)")]
    [InlineData("sqlserver", "MERGE t USING s ON t.a = s.a WHEN MATCHED THEN UPDATE SET b = 1 WHEN NOT MATCHED BY SOURCE THEN DELETE;")]
    [InlineData("sqlserver", "DELETE FROM a WHERE x = 1 DELETE FROM b WHERE y = 2")]
    public void OtherUsesOfDeleteAndUpdate_AreNotDestructive(string connector, string sql) =>
        Assert.Equal(StatementRisk.None, Analyze(connector, sql).Risk);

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

    [Theory]
    [InlineData("mysql", "ALTER TABLE t TRUNCATE PARTITION p0", "T")]
    [InlineData("mariadb", "CREATE OR REPLACE TABLE t (a int)", "T")]
    [InlineData("mariadb", "CREATE OR REPLACE DATABASE d", "D")]
    [InlineData("duckdb", "CREATE OR REPLACE TEMP TABLE t AS SELECT 1", "T")]
    [InlineData("firebird", "RECREATE TABLE t (a int)", "T")]
    [InlineData("odbc", "SELECT 1 DROP TABLE t", "T")]
    public void ReplacingOrEmptying_IsDestructive(string connector, string sql, string target)
    {
        var facts = Analyze(connector, sql);

        Assert.Equal(StatementRisk.Destructive, facts.Risk);
        Assert.Equal(target, facts.Target);
    }

    [Theory]
    [InlineData("postgresql", "CREATE OR REPLACE VIEW v AS SELECT 1")]
    [InlineData("oracle", "CREATE OR REPLACE PROCEDURE p AS BEGIN NULL; END;")]
    [InlineData("firebird", "RECREATE VIEW v AS SELECT 1 FROM t")]
    public void ReplacingWhatHoldsNoRows_IsNotDestructive(string connector, string sql) =>
        Assert.Equal(StatementRisk.None, Analyze(connector, sql).Risk);

    // What is inside the comment runs only on a server of that version or newer.
    [Theory]
    [InlineData("DELETE FROM orders /*!99999 WHERE id = 1 */", StatementRisk.Destructive)]
    [InlineData("UPDATE orders SET a = 1 /*!99999 WHERE id = 1 */", StatementRisk.Destructive)]
    [InlineData("/*!99999 SELECT */ DROP TABLE orders", StatementRisk.Destructive)]
    [InlineData("/*!99999 ( */ DROP TABLE orders", StatementRisk.Destructive)]
    [InlineData("DELETE /*!40000 QUICK */ FROM orders WHERE id = 1", StatementRisk.None)]
    [InlineData("SELECT /*!40001 SQL_NO_CACHE */ * FROM orders", StatementRisk.None)]
    public void AVersionedComment_DoesNotHideADestructiveCommand(string sql, StatementRisk risk)
    {
        Assert.Equal(risk, Analyze("mysql", sql).Risk);
        Assert.Equal(risk, Analyze("mariadb", sql).Risk);
    }
}
