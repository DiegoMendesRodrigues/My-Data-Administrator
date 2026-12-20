using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class StatementClassifierTests
{
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    [Theory]
    [InlineData("SELECT * FROM t")]
    [InlineData("  select a, replace(b, 'x', 'y') from t -- delete later")]
    [InlineData("WITH x AS (SELECT 1) SELECT * FROM x")]
    [InlineData("SELECT 'DROP TABLE t; DELETE FROM t' AS s")]
    [InlineData("SELECT \"update\", [insert], `delete` FROM t")]
    [InlineData("/* DROP TABLE t */ SELECT 1;")]
    [InlineData("SELECT 1; SELECT 2;")]
    [InlineData("VALUES (1), (2)")]
    [InlineData("EXPLAIN QUERY PLAN SELECT * FROM t")]
    [InlineData("PRAGMA table_info(t)")]
    [InlineData("PRAGMA main.index_list('t')")]
    [InlineData("BEGIN; SELECT 1; COMMIT")]
    [InlineData("SELECT updated_at, inserted_by FROM t")]
    public void Read(string sql) => Assert.Equal(StatementIntent.Read, Classifier.Classify("sqlite", sql));

    [Theory]
    [InlineData("INSERT INTO t VALUES (1)")]
    [InlineData("update t set a = 1")]
    [InlineData("DELETE FROM t")]
    [InlineData("REPLACE INTO t VALUES (1)")]
    [InlineData("WITH x AS (SELECT 1) DELETE FROM t")]
    [InlineData("WITH d AS (DELETE FROM t RETURNING *) SELECT * FROM d")]
    [InlineData("SELECT * FROM t FOR UPDATE")]
    [InlineData("SELECT * INTO backup FROM t")]
    [InlineData("SELECT 1; DELETE FROM t")]
    [InlineData("EXPLAIN ANALYZE DELETE FROM t")]
    [InlineData("BEGIN INSERT INTO t VALUES (1) END")]
    public void Write(string sql) => Assert.Equal(StatementIntent.Write, Classifier.Classify("sqlite", sql));

    [Theory]
    [InlineData("CREATE TABLE t (a int)")]
    [InlineData("drop table t")]
    [InlineData("ALTER TABLE t ADD b int")]
    [InlineData("SELECT 1; DROP TABLE t")]
    public void SchemaChange(string sql) => Assert.Equal(StatementIntent.SchemaChange, Classifier.Classify("sqlite", sql));

    [Theory]
    [InlineData("PRAGMA journal_mode = WAL")]
    [InlineData("PRAGMA wal_checkpoint(TRUNCATE)")]
    [InlineData("ATTACH DATABASE 'x.db' AS x")]
    [InlineData("VACUUM")]
    [InlineData("GRANT SELECT ON t TO u")]
    public void Administrative(string sql) => Assert.Equal(StatementIntent.Administrative, Classifier.Classify("sqlite", sql));

    [Theory]
    [InlineData("")]
    [InlineData("-- only a comment")]
    [InlineData("SELECT 'unterminated")]
    [InlineData("/* unterminated")]
    [InlineData("FROBNICATE t")]
    [InlineData("(SELECT 1)")]
    [InlineData("SELECT 1; FROBNICATE")]
    public void Unknown(string sql) => Assert.Equal(StatementIntent.Unknown, Classifier.Classify("sqlite", sql));
}

public sealed class DialectClassifierTests
{
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    [Theory]
    [InlineData("postgresql", "SELECT $$ DELETE FROM t $$")]
    [InlineData("postgresql", "SELECT $q$ it's ; DELETE FROM t $q$")]
    [InlineData("postgresql", "/* outer /* nested */ DELETE FROM t */ SELECT 1")]
    [InlineData("postgresql", "SELECT E'it\\'s', 'C:\\'")]
    [InlineData("mysql", "SELECT 1 # DELETE FROM t")]
    [InlineData("mysql", "SELECT 'a' -- DELETE FROM t")]
    [InlineData("sqlserver", "SELECT [delete], \"update\" FROM t")]
    [InlineData("sqlserver", "SELECT 1\nGO\nSELECT 2")]
    [InlineData("duckdb", "FROM t")]
    [InlineData("duckdb", "SUMMARIZE t")]
    public void Read(string connector, string sql) => Assert.Equal(StatementIntent.Read, Classifier.Classify(connector, sql));

    // Each of these hides a write from a lexer that reads the text differently from the server.
    [Theory]
    [InlineData("postgresql", "SELECT 'x\\'; BEGIN READ WRITE; DELETE FROM t; COMMIT; --'")]
    [InlineData("mysql", "SELECT 1 # '\n; SET SESSION TRANSACTION READ WRITE; DELETE FROM t; -- '")]
    [InlineData("mariadb", "SELECT 1 # '\n; DELETE FROM t; -- '")]
    [InlineData("mysql", "SELECT 1 /*!50000 ; DELETE FROM t */")]
    [InlineData("mysql", "/*!50000 DELETE FROM t */")]
    [InlineData("mariadb", "/*M!100000 DROP TABLE t */")]
    public void Hidden_writes_are_not_read(string connector, string sql) =>
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify(connector, sql));

    [Theory]
    [InlineData("SELECT 1 DROP TABLE t", StatementIntent.SchemaChange)]
    [InlineData("SELECT 1 EXEC sp_x", StatementIntent.Administrative)]
    [InlineData("SELECT 1 DELETE FROM t", StatementIntent.Write)]
    [InlineData("SELECT 1 TRUNCATE TABLE t", StatementIntent.SchemaChange)]
    public void TSql_without_semicolons_takes_the_strongest_statement(string sql, StatementIntent expected) =>
        Assert.Equal(expected, Classifier.Classify("sqlserver", sql));

    [Fact]
    public void Backslash_readings_that_disagree_are_unknown()
    {
        // With backslash escapes the string runs on and hides the DELETE; without them it does not.
        Assert.Equal(StatementIntent.Unknown, Classifier.Classify("mysql", "SELECT 'a\\'; DELETE FROM t; SELECT '"));
    }

    [Fact]
    public void Unknown_connector_uses_the_conservative_ansi_dialect()
    {
        Assert.Equal(StatementIntent.Read, Classifier.Classify("something-new", "SELECT 1"));
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify("something-new", "SELECT 'x\\'; DELETE FROM t; --'"));
    }
}
