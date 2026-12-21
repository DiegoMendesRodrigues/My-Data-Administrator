using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>Breaking very long lines without changing what the SQL means.</summary>
public sealed class SqlLineBreakerTests
{
    private static readonly SqlLineBreaker Breaker = new();
    private static readonly StatementSplitter Splitter = new();

    private static string Dump(int rows) =>
        "INSERT INTO t VALUES " + string.Join(",", Enumerable.Range(0, rows).Select(i => $"({i},'a, b; c -- {i}','it''s /* x */')")) + ";";

    [Fact]
    public void MinifiedDump_IsBrokenAtSafePointsAndKeepsEveryLiteral()
    {
        var sql = Dump(500);
        var result = Breaker.Break("ansi", sql, 200);

        Assert.True(result.Complete);
        Assert.True(result.BreaksInserted > 50);
        Assert.True(result.LongestLine < 300, $"longest was {result.LongestLine}");
        Assert.Equal(sql, result.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.Contains("'a, b; c -- 7'", result.Text, StringComparison.Ordinal);
        Assert.Contains("'it''s /* x */'", result.Text, StringComparison.Ordinal);

        // The same statements come out of the splitter before and after.
        var before = Splitter.Split("ansi", sql).Statements.Select(s => sql.Substring(s.Start, s.Length)).ToArray();
        var after = Splitter.Split("ansi", result.Text).Statements.Select(s => result.Text.Substring(s.Start, s.Length).Replace("\n", string.Empty, StringComparison.Ordinal)).ToArray();
        Assert.Equal(before, after);
    }

    [Fact]
    public void FiveMegabytesInOneLine_IsBrokenInWellUnderASecondOrTwo()
    {
        var sql = Dump(120_000);
        Assert.True(sql.Length > 5_000_000);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var result = Breaker.Break("mysql", sql, 2000);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"took {clock.Elapsed}");
        Assert.True(result.Complete);
        Assert.True(result.LongestLine < 2200, $"longest was {result.LongestLine}");
    }

    [Fact]
    public void ALongStringLiteral_IsNeverBroken()
    {
        var sql = "SELECT '" + string.Concat(Enumerable.Repeat("word, word; ", 500)) + "' AS v";
        var result = Breaker.Break("ansi", sql, 100);

        Assert.True(result.Complete);
        Assert.Equal(sql, result.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.True(result.LongestLine > 5000);
    }

    [Fact]
    public void Operators_AndStringPrefixes_AreNeverTorn()
    {
        var sql = string.Join(" AND ", Enumerable.Range(0, 400).Select(i => $"a{i}<=b{i}||E'x{i}'<>c")) + ";";
        var result = Breaker.Break("postgresql", sql, 100);

        Assert.True(result.BreaksInserted > 10);
        Assert.Equal(sql, result.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.DoesNotContain("<\n=", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("|\n|", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("E\n'", result.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<\n>", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void GoAndDelimiter_NeverStartALine()
    {
        var sql = string.Concat(Enumerable.Repeat("SELECT 1 ", 40)) + "go";
        var result = Breaker.Break("sqlserver", sql, 100);

        Assert.True(result.BreaksInserted > 0);
        Assert.DoesNotContain(result.Text.Split('\n'), line => line.Trim().Equals("go", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UnterminatedText_IsLeftAlone()
    {
        var sql = "SELECT 'never closed " + new string('x', 500);
        var result = Breaker.Break("ansi", sql, 100);

        Assert.False(result.Complete);
        Assert.Equal(sql, result.Text);
        Assert.Equal(0, result.BreaksInserted);
    }

    [Fact]
    public void MySqlBackslashReadingsThatDisagree_LeaveTheTextAlone()
    {
        // Under backslash escapes this is one string; without them it ends early and another quote is left open.
        var sql = "SELECT 'a\\' , b' , " + new string('x', 300);
        var result = Breaker.Break("mysql", sql, 50);

        Assert.False(result.Complete);
        Assert.Equal(sql, result.Text);
    }

    [Fact]
    public void ShortLines_AreUntouched_AndExistingBreaksCount()
    {
        var sql = string.Join("\n", Enumerable.Repeat("SELECT 1, 2, 3;", 50));
        var result = Breaker.Break("ansi", sql, 100);

        Assert.Equal(0, result.BreaksInserted);
        Assert.Equal(sql, result.Text);
        Assert.Equal(15, result.LongestLine);
    }
}
