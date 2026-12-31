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
    [InlineData("SELECT NEXT VALUE FOR dbo.seq", StatementIntent.Write)]
    [InlineData("SELECT next /* c */ value for dbo.seq AS n FROM t", StatementIntent.Write)]
    [InlineData("WITH x AS (SELECT NEXT VALUE FOR s AS n) SELECT n FROM x", StatementIntent.Write)]
    [InlineData("SELECT 'NEXT VALUE FOR s' AS t -- NEXT VALUE FOR s", StatementIntent.Read)]
    [InlineData("SELECT next, value FROM t", StatementIntent.Read)]
    public void ASequenceValueIsAWriteInTSql(string sql, StatementIntent expected) => Assert.Equal(expected, Classifier.Classify("sqlserver", sql));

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

    // Ways around the read-only mode that look like a read or like transaction control.
    [Theory]
    [InlineData("sqlserver", "BEGIN EXEC p END")]
    [InlineData("sqlserver", "BEGIN TRY EXEC p END TRY BEGIN CATCH END CATCH")]
    [InlineData("sqlserver", "COMMIT EXEC p")]
    [InlineData("sqlserver", "SELECT 1 DENY SELECT ON t TO u")]
    [InlineData("sqlserver", "SELECT 1 DBCC FREEPROCCACHE")]
    [InlineData("sqlserver", "SELECT 1 DISABLE TRIGGER g ON t")]
    [InlineData("postgresql", "BEGIN READ WRITE")]
    [InlineData("postgresql", "START TRANSACTION ISOLATION LEVEL SERIALIZABLE, READ WRITE")]
    [InlineData("mysql", "START TRANSACTION READ WRITE")]
    [InlineData("postgresql", "SELECT set_config('default_transaction_read_only', 'off', false)")]
    [InlineData("postgresql", "SELECT pg_terminate_backend(1)")]
    [InlineData("postgresql", "EXPLAIN ANALYZE SELECT pg_catalog.pg_reload_conf()")]
    [InlineData("postgresql", "EXPLAIN (\"analyze\") DELETE FROM t")]
    [InlineData("sqlite", "PRAGMA user_version(5)")]
    [InlineData("sqlite", "PRAGMA main.journal_mode(wal)")]
    [InlineData("sqlite", "PRAGMA foreign_keys(0)")]
    public void Ways_around_read_only_are_not_read(string connector, string sql) =>
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify(connector, sql));

    [Theory]
    [InlineData("sqlserver", "BEGIN TRANSACTION")]
    [InlineData("sqlserver", "BEGIN SELECT 1 END")]
    [InlineData("postgresql", "BEGIN ISOLATION LEVEL SERIALIZABLE READ ONLY")]
    [InlineData("postgresql", "SELECT set_config FROM t")]
    [InlineData("postgresql", "EXPLAIN (FORMAT JSON) SELECT 1")]
    [InlineData("sqlite", "PRAGMA table_info(t)")]
    [InlineData("sqlite", "PRAGMA main.index_list('t')")]
    [InlineData("sqlite", "PRAGMA user_version")]
    [InlineData("mysql", "SELECT 1 /*!50000 + 1 */ -- */")]
    [InlineData("mysql", "SELECT 1 -- a\r\n+ 1")]
    public void Ordinary_reads_stay_read(string connector, string sql) =>
        Assert.Equal(StatementIntent.Read, Classifier.Classify(connector, sql));

    // Characters on which the server and a careless lexer disagree about where a comment, a name or a string ends.
    [Theory]
    [InlineData("postgresql", "SELECT 1 -- x\r; DROP TABLE t; SELECT 1\n+1")]
    [InlineData("duckdb", "SELECT 1 -- x\r; DROP TABLE t; SELECT 1\n+1")]
    [InlineData("sqlserver", "SELECT 1 -- x\rDROP TABLE t\n+1")]
    [InlineData("mysql", "SELECT 1 /*!99999 ' */ ; DROP TABLE t; -- '*/")]
    [InlineData("mysql", "SELECT 1 /*!99999 -- */ ; DROP TABLE t; \n*/")]
    [InlineData("mysql", "SELECT 1 --\u00a01; DROP TABLE t")]
    [InlineData("postgresql", "SELECT 1 AS \u20ac$$; DROP TABLE t; SELECT 1 AS \u20ac$$")]
    [InlineData("postgresql", "SELECT 1 AS \u00a0$$; DROP TABLE t; SELECT 1 AS \u00a0$$")]
    public void Lexical_disagreements_do_not_hide_a_write(string connector, string sql) =>
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify(connector, sql));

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

    [Theory]
    [InlineData("sqlserver", "EXPLAIN EXEC sp_who", StatementIntent.Administrative)]
    [InlineData("sqlserver", "EXPLAIN DROP TABLE t", StatementIntent.SchemaChange)]
    [InlineData("oracle", "EXPLAIN PLAN INTO other_table FOR SELECT 1 FROM dual", StatementIntent.Write)]
    [InlineData("oracle", "EXPLAIN PLAN FOR SELECT 1 FROM dual", StatementIntent.Read)]
    public void Explain_ThatRunsOrWrites_IsNotARead(string connector, string sql, StatementIntent expected) =>
        Assert.Equal(expected, Classifier.Classify(connector, sql));

    [Theory]
    [InlineData("SELECT \"pg_terminate_backend\"(1)")]
    [InlineData("SELECT pg_catalog.\"set_config\"('default_transaction_read_only', 'off', false)")]
    [InlineData("SELECT U&\"\\0073et_config\"('a', 'b', false)")]
    [InlineData("SELECT U&\"!0073et_config\" UESCAPE '!' ('a', 'b', false)")]
    [InlineData("SELECT lo_from_bytea(0, 'x')")]
    [InlineData("SELECT dblink_send_query('c', 'DELETE FROM t')")]
    [InlineData("SELECT pg_logical_slot_get_changes('s', NULL, NULL)")]
    public void PostgreSqlFunctions_ThatChangeTheServer_AreNotAReadUnderAnyQuoting(string sql) =>
        Assert.Equal(StatementIntent.Administrative, Classifier.Classify("postgresql", sql));

    [Theory]
    [InlineData("SELECT \"set_config\" FROM \"t\"")]
    [InlineData("SELECT U&\"d\\0061t\" FROM t")]
    [InlineData("SELECT \"lower\"(a) FROM t")]
    public void PostgreSqlQuotedNames_ThatCallNothingDangerous_StayRead(string sql) =>
        Assert.Equal(StatementIntent.Read, Classifier.Classify("postgresql", sql));

    [Theory]
    [InlineData("SELECT * FROM OPENQUERY(srv, 'DELETE FROM t')", StatementIntent.Administrative)]
    [InlineData("SELECT * FROM OPENROWSET('MSOLEDBSQL', 'x', 'DELETE FROM t')", StatementIntent.Administrative)]
    [InlineData("SELECT * FROM OPENROWSET(BULK 'c:\\x.csv', SINGLE_CLOB) AS r", StatementIntent.Read)]
    public void TSqlPassThrough_IsNotARead(string sql, StatementIntent expected) =>
        Assert.Equal(expected, Classifier.Classify("sqlserver", sql));

    [Theory]
    [InlineData("oracle", "SELECT s.NEXTVAL FROM dual", StatementIntent.Write)]
    [InlineData("db2", "SELECT NEXT VALUE FOR s FROM sysibm.sysdummy1", StatementIntent.Write)]
    [InlineData("db2", "VALUES NEXTVAL FOR s", StatementIntent.Write)]
    [InlineData("mariadb", "SELECT NEXTVAL(s)", StatementIntent.Write)]
    [InlineData("firebird", "SELECT GEN_ID(g, 1) FROM RDB$DATABASE", StatementIntent.Write)]
    [InlineData("firebird", "SELECT GEN_ID(g, 0) FROM RDB$DATABASE", StatementIntent.Read)]
    [InlineData("oracle", "SELECT s.CURRVAL FROM dual", StatementIntent.Read)]
    [InlineData("mysql", "SELECT nextval FROM t", StatementIntent.Read)]
    public void MovingASequence_IsAWrite(string connector, string sql, StatementIntent expected) =>
        Assert.Equal(expected, Classifier.Classify(connector, sql));

    [Theory]
    [InlineData("odbc", StatementIntent.Administrative)]
    [InlineData("ansi", StatementIntent.Administrative)]
    [InlineData("couchbase", StatementIntent.Read)]
    public void OdbcOfUnknownDialect_MayBeASqlServer(string connector, StatementIntent expected) =>
        Assert.Equal(expected, Classifier.Classify(connector, "SELECT 1 EXEC p"));

    // A server older than 9.99.99 skips the comment and runs what is after it.
    [Theory]
    [InlineData("/*!99999 EXPLAIN */ DELETE FROM t WHERE id = 1")]
    [InlineData("/*!99999 SELECT */ FLUSH TABLES")]
    [InlineData("/*!99999 EXPLAIN */ /*!40000 DELETE FROM t */")]
    [InlineData("SELECT 1 /*!99999 ; SELECT */ FLUSH TABLES")]
    public void AStatementThatStartsInAVersionedComment_IsNeverARead(string sql)
    {
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify("mysql", sql));
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify("mariadb", sql));
    }

    [Fact]
    public void AVersionedComment_InsideARead_StaysARead() =>
        Assert.Equal(StatementIntent.Read, Classifier.Classify("mysql", "SELECT /*!40001 SQL_NO_CACHE */ * FROM t"));
}
