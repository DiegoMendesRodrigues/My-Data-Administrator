using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Oracle: <c>q'[...]'</c> strings, PL/SQL blocks ended by a slash line, and the read-only classification (ADR-MDA-032).</summary>
public sealed class OracleDialectTests
{
    private static readonly StatementSplitter Splitter = new();
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    private static string[] Split(string sql)
    {
        var result = Splitter.Split("oracle", sql);
        return [.. result.Statements.Select(s => sql.Substring(s.Start, s.Length))];
    }

    [Theory]
    [InlineData("SELECT 1 FROM dual; SELECT 2 FROM dual", new[] { "SELECT 1 FROM dual", "SELECT 2 FROM dual" })]
    [InlineData("SELECT q'[it's; here]' FROM dual; SELECT 2 FROM dual", new[] { "SELECT q'[it's; here]' FROM dual", "SELECT 2 FROM dual" })]
    [InlineData("SELECT Q'#a;b#' FROM dual", new[] { "SELECT Q'#a;b#' FROM dual" })]
    [InlineData("SELECT nq'{a;b}' FROM dual", new[] { "SELECT nq'{a;b}' FROM dual" })]
    [InlineData("SELECT 'a;b' FROM dual; SELECT \"x;y\" FROM t", new[] { "SELECT 'a;b' FROM dual", "SELECT \"x;y\" FROM t" })]
    [InlineData("SELECT 1 FROM dual\n/\nSELECT 2 FROM dual\n/", new[] { "SELECT 1 FROM dual", "SELECT 2 FROM dual" })]
    [InlineData("SELECT /* a; b */ 1 FROM dual", new[] { "SELECT /* a; b */ 1 FROM dual" })]
    public void Plain_statements(string sql, string[] expected) => Assert.Equal(expected, Split(sql));

    [Fact]
    public void Anonymous_block_ends_only_at_the_slash_line()
    {
        const string sql = "BEGIN\n  UPDATE t SET a = 1;\n  DELETE FROM u;\nEND;\n/\nSELECT 1 FROM dual";

        Assert.Equal(["BEGIN\n  UPDATE t SET a = 1;\n  DELETE FROM u;\nEND;", "SELECT 1 FROM dual"], Split(sql));
    }

    [Fact]
    public void Create_procedure_and_package_bodies_are_blocks()
    {
        const string procedure = "CREATE OR REPLACE PROCEDURE p AS\nBEGIN\n  NULL;\n  NULL;\nEND;\n/\nSELECT 1 FROM dual";
        const string package = "CREATE OR REPLACE EDITIONABLE PACKAGE BODY pk AS\n  PROCEDURE a IS BEGIN NULL; END;\nEND pk;\n/";

        Assert.Equal(2, Split(procedure).Length);
        Assert.Single(Split(package));
        Assert.Equal(["CREATE TABLE t (a NUMBER)", "SELECT 1 FROM dual"], Split("CREATE TABLE t (a NUMBER); SELECT 1 FROM dual"));
    }

    [Fact]
    public void A_division_sign_inside_a_line_is_not_a_terminator() =>
        Assert.Equal(["SELECT 4 / 2 FROM dual"], Split("SELECT 4 / 2 FROM dual"));

    [Theory]
    [InlineData("SELECT * FROM emp WHERE ename = q'[o'neil]'")]
    [InlineData("WITH x AS (SELECT 1 a FROM dual) SELECT a FROM x")]
    [InlineData("SELECT /*+ INDEX(e ix) */ * FROM emp e")]
    [InlineData("SELECT * FROM emp FETCH FIRST 5 ROWS ONLY")]
    public void Reads(string sql) => Assert.Equal(StatementIntent.Read, Classifier.Classify("oracle", sql));

    [Theory]
    [InlineData("SELECT * FROM emp FOR UPDATE", StatementIntent.Write)]
    [InlineData("MERGE INTO t USING s ON (t.a = s.a) WHEN MATCHED THEN UPDATE SET t.b = s.b", StatementIntent.Write)]
    [InlineData("INSERT INTO t VALUES (1)", StatementIntent.Write)]
    [InlineData("DROP TABLE t", StatementIntent.SchemaChange)]
    [InlineData("TRUNCATE TABLE t", StatementIntent.SchemaChange)]
    [InlineData("BEGIN NULL; END;", StatementIntent.Administrative)]
    [InlineData("BEGIN pkg.do_it; END;\n/", StatementIntent.Administrative)]
    [InlineData("DECLARE x NUMBER; BEGIN x := 1; END;", StatementIntent.Administrative)]
    [InlineData("SELECT 1 FROM dual; DROP TABLE t", StatementIntent.SchemaChange)]
    [InlineData("SELECT q'[x]' FROM dual; DELETE FROM t", StatementIntent.Write)]
    [InlineData("GRANT SELECT ON t TO u", StatementIntent.Administrative)]
    [InlineData("CALL pkg.proc()", StatementIntent.Administrative)]
    public void Everything_else_is_not_a_read(string sql, StatementIntent expected) => Assert.Equal(expected, Classifier.Classify("oracle", sql));

    [Fact]
    public void An_alternative_quote_cannot_hide_a_statement_from_the_classifier() =>
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify("oracle", "SELECT q'[x]'; DROP TABLE t; SELECT ']' FROM dual"));
}
