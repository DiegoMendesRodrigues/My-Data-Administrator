using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Sql;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class StatementClassifierTests
{
    private static readonly ConservativeStatementClassifier Classifier = new();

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
    [InlineData("SELECT $$ DELETE FROM t $$")]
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
