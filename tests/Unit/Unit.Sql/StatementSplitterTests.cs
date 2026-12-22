using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Statement splitting per dialect (RF-MDA-022).</summary>
public sealed class StatementSplitterTests
{
    private static readonly StatementSplitter Splitter = new();

    private static string[] Split(string dialect, string sql)
    {
        var result = Splitter.Split(dialect, sql);
        return [.. result.Statements.Select(s => sql.Substring(s.Start, s.Length))];
    }

    [Theory]
    [InlineData("ansi", "SELECT 1; SELECT 2;", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("ansi", "SELECT 1;;  ; SELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("ansi", "SELECT ';' ; SELECT \";\"", new[] { "SELECT ';'", "SELECT \";\"" })]
    [InlineData("ansi", "SELECT 1 -- a; b\n; SELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("ansi", "SELECT /* ; */ 1; SELECT 2", new[] { "SELECT /* ; */ 1", "SELECT 2" })]
    [InlineData("ansi", "  -- only a comment\n  ", new string[0])]
    [InlineData("ansi", "", new string[0])]
    [InlineData("sqlite", "SELECT `a;b`, [c;d] FROM t; SELECT 2", new[] { "SELECT `a;b`, [c;d] FROM t", "SELECT 2" })]
    public void Common_rules_apply_to_every_dialect(string dialect, string sql, string[] expected) =>
        Assert.Equal(expected, Split(dialect, sql));

    [Theory]
    [InlineData("SELECT 1\nGO\nSELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 1\n  go  \nSELECT 2\nGO", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 1\nGO -- batch end\nSELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 1\nGO 1\nSELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 'a\nGO\nb'", new[] { "SELECT 'a\nGO\nb'" })]
    [InlineData("SELECT 1 /*\nGO\n*/", new[] { "SELECT 1" })]
    [InlineData("SELECT 1 AS GO", new[] { "SELECT 1 AS GO" })]
    [InlineData("SELECT 1; SELECT 2\nGO\nSELECT 3", new[] { "SELECT 1", "SELECT 2", "SELECT 3" })]
    [InlineData("/* a /* nested */ b */ SELECT 1", new[] { "SELECT 1" })]
    public void TSql_batches(string sql, string[] expected) => Assert.Equal(expected, Split("tsql", sql));

    [Fact]
    public void TSql_go_with_a_count_above_one_is_reported()
    {
        Assert.True(Splitter.Split("tsql", "SELECT 1\nGO 5").HasBatchRepeat);
        Assert.False(Splitter.Split("tsql", "SELECT 1\nGO 1").HasBatchRepeat);
    }

    [Theory]
    [InlineData("SELECT $$a;b$$; SELECT 2", new[] { "SELECT $$a;b$$", "SELECT 2" })]
    [InlineData("SELECT $f$ a;$$; $f$; SELECT 2", new[] { "SELECT $f$ a;$$; $f$", "SELECT 2" })]
    [InlineData("SELECT $1; SELECT 2", new[] { "SELECT $1", "SELECT 2" })]
    [InlineData("/* a; /* b; */ c; */ SELECT 1; SELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT E'it\\'s;'; SELECT 2", new[] { "SELECT E'it\\'s;'", "SELECT 2" })]
    [InlineData("SELECT 'a\\'; SELECT 2", new[] { "SELECT 'a\\'", "SELECT 2" })]
    [InlineData("CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1; SELECT 2; END; SELECT 3", new[] { "CREATE FUNCTION f() RETURNS int LANGUAGE sql BEGIN ATOMIC SELECT 1; SELECT 2; END", "SELECT 3" })]
    [InlineData("CREATE OR REPLACE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT CASE WHEN true THEN 1 END; END; SELECT 3", new[] { "CREATE OR REPLACE FUNCTION f() RETURNS int BEGIN ATOMIC SELECT CASE WHEN true THEN 1 END; END", "SELECT 3" })]
    [InlineData("BEGIN; SELECT 1; COMMIT", new[] { "BEGIN", "SELECT 1", "COMMIT" })]
    public void PostgreSql_rules(string sql, string[] expected) => Assert.Equal(expected, Split("pgsql", sql));

    [Theory]
    [InlineData("SELECT 1 # a; b\n; SELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 1 -- a; b\n; SELECT 2", new[] { "SELECT 1", "SELECT 2" })]
    [InlineData("SELECT 1 --a; SELECT 2", new[] { "SELECT 1 --a", "SELECT 2" })]
    [InlineData("SELECT 'a\\'; b'; SELECT 2", new[] { "SELECT 'a\\'; b'", "SELECT 2" })]
    [InlineData("SELECT `a;b`; SELECT 2", new[] { "SELECT `a;b`", "SELECT 2" })]
    // The server runs what is inside /*! */, semicolon included, so it splits there.
    [InlineData("SELECT /*! 1; */ 2; SELECT 3", new[] { "SELECT /*! 1", "2", "SELECT 3" })]
    [InlineData("DELIMITER $$\nCREATE PROCEDURE p() BEGIN SELECT 1; SELECT 2; END$$\nDELIMITER ;\nSELECT 3;", new[] { "CREATE PROCEDURE p() BEGIN SELECT 1; SELECT 2; END", "SELECT 3" })]
    [InlineData("delimiter //\nSELECT 1; SELECT 2//\nSELECT 3//", new[] { "SELECT 1; SELECT 2", "SELECT 3" })]
    public void MySql_rules(string sql, string[] expected)
    {
        Assert.Equal(expected, Split("mysql", sql));
        Assert.Equal(expected, Split("mariadb", sql));
    }

    [Theory]
    [InlineData("CREATE TRIGGER t AFTER INSERT ON a BEGIN INSERT INTO b VALUES (1); UPDATE c SET x = 1; END; SELECT 2", new[] { "CREATE TRIGGER t AFTER INSERT ON a BEGIN INSERT INTO b VALUES (1); UPDATE c SET x = 1; END", "SELECT 2" })]
    [InlineData("CREATE TEMP TRIGGER t AFTER INSERT ON a BEGIN SELECT CASE WHEN 1 THEN 2 END; END; SELECT 2", new[] { "CREATE TEMP TRIGGER t AFTER INSERT ON a BEGIN SELECT CASE WHEN 1 THEN 2 END; END", "SELECT 2" })]
    [InlineData("BEGIN TRANSACTION; SELECT 1; COMMIT", new[] { "BEGIN TRANSACTION", "SELECT 1", "COMMIT" })]
    [InlineData("CREATE TABLE t (a); CREATE TRIGGER x BEFORE DELETE ON t BEGIN SELECT 1; END", new[] { "CREATE TABLE t (a)", "CREATE TRIGGER x BEFORE DELETE ON t BEGIN SELECT 1; END" })]
    public void Sqlite_rules(string sql, string[] expected) => Assert.Equal(expected, Split("sqlite", sql));

    [Fact]
    public void DuckDb_reads_dollar_quoting_and_nested_comments()
    {
        Assert.Equal(["SELECT $$a;b$$", "SELECT 2"], Split("duckdb", "SELECT $$a;b$$; SELECT 2"));
        Assert.Equal(["SELECT 1"], Split("duckdb", "/* a /* b */ ; */ SELECT 1"));
    }

    [Theory]
    [InlineData("ansi", "SELECT 'open")]
    [InlineData("ansi", "SELECT 1; /* open")]
    [InlineData("tsql", "SELECT [open")]
    [InlineData("pgsql", "SELECT $$ open")]
    public void Unterminated_text_is_reported_and_the_last_statement_runs_to_the_end(string dialect, string sql)
    {
        var result = Splitter.Split(dialect, sql);

        Assert.False(result.IsComplete);
        Assert.NotEmpty(result.Statements);
    }

    [Fact]
    public void Extent_reaches_the_next_statement_so_the_caret_can_be_mapped()
    {
        const string sql = "SELECT 1;  -- note\nSELECT 2";
        var spans = Splitter.Split("ansi", sql).Statements;

        Assert.Equal(2, spans.Count);
        Assert.Equal(0, spans[0].Start);
        Assert.Equal(8, spans[0].Length);
        Assert.Equal(sql.IndexOf("SELECT 2", StringComparison.Ordinal), spans[0].ExtentEnd);
        Assert.Equal(sql.Length, spans[1].ExtentEnd);
    }

    [Fact]
    public void Unknown_dialect_falls_back_to_ansi()
    {
        Assert.Equal(["SELECT 1", "SELECT 2"], Split("klingon", "SELECT 1; SELECT 2"));
    }

    [Fact]
    public void Twenty_megabytes_split_quickly()
    {
        var statement = "INSERT INTO t (a, b) VALUES (1, 'x;y'); -- note\n";
        var sql = string.Concat(Enumerable.Repeat(statement, 20 * 1024 * 1024 / statement.Length));
        Splitter.Split("pgsql", "SELECT 1"); // warm up

        var watch = Stopwatch.StartNew();
        var result = Splitter.Split("pgsql", sql);
        watch.Stop();

        Assert.True(result.IsComplete);
        Assert.True(result.Statements.Count > 400_000);
        // Generous: it catches quadratic behavior, not machine noise.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"Splitting took {watch.Elapsed}.");
    }
}

public sealed class SqlDialectRegistryTests
{
    private static readonly SqlDialectRegistry Registry = new();

    [Theory]
    [InlineData("sqlserver", "tsql")]
    [InlineData("postgresql", "pgsql")]
    [InlineData("mysql", "mysql")]
    [InlineData("mariadb", "mariadb")]
    [InlineData("sqlite", "sqlite")]
    [InlineData("duckdb", "duckdb")]
    public void Priority_connectors_have_their_dialect(string connector, string dialect)
    {
        Assert.True(Registry.IsMapped(connector));
        Assert.Equal(dialect, Registry.Resolve(connector).Id);
    }

    [Fact]
    public void Unmapped_connector_resolves_to_ansi_but_is_not_mapped()
    {
        Assert.False(Registry.IsMapped("future"));
        Assert.Equal(SqlDialectIds.Ansi, Registry.Resolve("future").Id);
    }

    [Fact]
    public void Every_dialect_has_a_lexer_profile()
    {
        foreach (var dialect in Registry.Dialects)
        {
            Assert.Equal(dialect.Id, SqlLexerProfile.For(dialect.Id).DialectId);
        }
    }
}
