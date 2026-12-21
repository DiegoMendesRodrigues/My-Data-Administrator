using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Firebird: <c>SET TERM</c>, PSQL bodies (EXECUTE BLOCK, triggers, procedures) and classification (ADR-MDA-033).</summary>
public sealed class FirebirdDialectTests
{
    private static readonly StatementSplitter Splitter = new();
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    private static string[] Split(string sql) =>
        [.. Splitter.Split("firebird", sql).Statements.Select(s => sql.Substring(s.Start, s.Length).Trim())];

    [Fact]
    public void Plain_statements_split_at_semicolons()
    {
        Assert.Equal(["SELECT 1 FROM RDB$DATABASE", "SELECT 'a;b' FROM RDB$DATABASE"], Split("SELECT 1 FROM RDB$DATABASE; SELECT 'a;b' FROM RDB$DATABASE"));
    }

    [Fact]
    public void Execute_block_is_one_statement()
    {
        var block = "EXECUTE BLOCK AS DECLARE v INT; BEGIN v = 1; IF (v = 1) THEN BEGIN v = 2; END END";
        Assert.Equal([block, "SELECT 2 FROM RDB$DATABASE"], Split(block + "; SELECT 2 FROM RDB$DATABASE"));
    }

    [Fact]
    public void Trigger_with_case_is_one_statement()
    {
        var trigger = "CREATE TRIGGER t1 FOR items BEFORE INSERT AS BEGIN NEW.n = CASE WHEN NEW.n IS NULL THEN 0 ELSE NEW.n END; END";
        Assert.Equal([trigger, "SELECT 1 FROM RDB$DATABASE"], Split(trigger + "; SELECT 1 FROM RDB$DATABASE"));
    }

    [Fact]
    public void Procedure_with_declarations_before_begin_is_one_statement()
    {
        var procedure = "CREATE OR ALTER PROCEDURE p (a INT) RETURNS (b INT) AS DECLARE x INT = 1; BEGIN b = a + x; SUSPEND; END";
        Assert.Equal([procedure], Split(procedure));
    }

    [Fact]
    public void Set_term_changes_the_terminator_and_is_not_a_statement()
    {
        var body = "CREATE TRIGGER t1 FOR items BEFORE INSERT AS BEGIN NEW.n = 1; END";
        var script = $"SET TERM ^ ;\n{body}^\nSET TERM ; ^\nSELECT 1 FROM RDB$DATABASE;";
        Assert.Equal([body, "SELECT 1 FROM RDB$DATABASE"], Split(script));
    }

    [Theory]
    [InlineData("SELECT * FROM t", StatementIntent.Read)]
    [InlineData("WITH a AS (SELECT 1 FROM RDB$DATABASE) SELECT * FROM a", StatementIntent.Read)]
    [InlineData("INSERT INTO t VALUES (1)", StatementIntent.Write)]
    [InlineData("DELETE FROM t", StatementIntent.Write)]
    [InlineData("CREATE TABLE t (a INT)", StatementIntent.SchemaChange)]
    [InlineData("RECREATE TABLE t (a INT)", StatementIntent.SchemaChange)]
    [InlineData("DROP TABLE t", StatementIntent.SchemaChange)]
    public void Classifies_the_intent(string sql, StatementIntent expected) => Assert.Equal(expected, Classifier.Classify("firebird", sql));

    [Fact]
    public void Execute_block_is_never_a_read() =>
        Assert.NotEqual(StatementIntent.Read, Classifier.Classify("firebird", "EXECUTE BLOCK AS BEGIN DELETE FROM t; END"));
}
