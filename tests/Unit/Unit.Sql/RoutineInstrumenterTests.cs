using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

public sealed class RoutineInstrumenterTests
{
    // Each probe shows as P<line>(<visible variables>) in the text.
    private static Result<RoutineInstrumentation> Instrument(string body, params string[] parameters) =>
        new RoutineInstrumenter().Instrument(
            body.ReplaceLineEndings("\n"),
            parameters,
            (line, variables) => $"P{line}({string.Join(",", variables.Select(v => v.IsRecord ? v.Name + "*" : v.Name))})");

    [Fact]
    public void EveryStatementGetsAProbeOnItsLine_WithTheVariablesItCanSee()
    {
        var result = Instrument("""
            DECLARE
              total int := 0;
              r record;
              c CURSOR FOR SELECT 1;
            BEGIN
              FOR i IN 1..n LOOP
                total := total + i;
              END LOOP;
              RETURN total;
            END
            """, "n");

        Assert.Equal([6, 7, 9], result.Value.Lines);
        Assert.Equal("""
            DECLARE mda_probe__ boolean;
              total int := 0;
              r record;
              c CURSOR FOR SELECT 1;
            BEGIN
              mda_probe__ := P6(n,total,r*); FOR i IN 1..n LOOP
                mda_probe__ := P7(n,total,r*,i); total := total + i;
              END LOOP;
              mda_probe__ := P9(n,total,r*); RETURN total;
            END
            """.ReplaceLineEndings("\n"), result.Value.Body);
    }

    [Theory]
    [InlineData("BEGIN IF a THEN x := 1; ELSIF b THEN x := 2; ELSE x := 3; END IF; END", 4)]
    [InlineData("BEGIN IF CASE WHEN a THEN 1 END = 1 THEN NULL; END IF; END", 2)]
    [InlineData("BEGIN CASE x WHEN 1 THEN NULL; ELSE NULL; END CASE; END;", 3)]
    [InlineData("BEGIN x := CASE WHEN a THEN 1 ELSE 2 END; END", 1)]
    [InlineData("BEGIN <<l>> LOOP EXIT l; END LOOP l; END", 2)]
    [InlineData("BEGIN WHILE r.end < 3 LOOP NULL; END LOOP; END", 2)]
    [InlineData("BEGIN BEGIN NULL; EXCEPTION WHEN OTHERS THEN RAISE; END; END", 3)]
    [InlineData("BEGIN RAISE NOTICE 'begin; end; commit'; /* commit; */ -- rollback;\n END", 1)]
    [InlineData("#variable_conflict use_column\nBEGIN commit := 1; END", 1)]
    [InlineData("BEGIN FOREACH v IN ARRAY a LOOP PERFORM (SELECT 1); END LOOP; END", 2)]
    public void TheBlocksOfTheLanguageAreFollowed(string body, int statements)
    {
        var result = Instrument(body);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(statements, result.Value.Body.Split("mda_probe__ := ").Length - 1);
    }

    [Theory]
    [InlineData("BEGIN COMMIT; END", "debug.transaction_control")]
    [InlineData("BEGIN IF a THEN ROLLBACK AND CHAIN; END IF; END", "debug.transaction_control")]
    [InlineData("BEGIN NULL; END; SELECT 1;", "debug.body_unclear")]
    [InlineData("BEGIN x := 'open; END", "debug.body_unclear")]
    [InlineData("BEGIN IF a THEN NULL; END", "debug.body_unclear")]
    [InlineData("BEGIN (SELECT 1); END", "debug.body_unclear")]
    [InlineData("DECLARE mda_probe__ int; BEGIN NULL; END", "debug.name_in_use")]
    public void WhatIsNotUnderstoodOrCannotBeUndoneIsRefused(string body, string code) =>
        Assert.Equal(code, Instrument(body).Error!.Code);

    [Fact]
    public void ADeepNestingIsRefusedInsteadOfExhaustingTheStack() =>
        Assert.Equal(
            "debug.body_unclear",
            Instrument("BEGIN " + string.Concat(Enumerable.Repeat("IF a THEN ", 5000)) + "NULL;").Error!.Code);
}
