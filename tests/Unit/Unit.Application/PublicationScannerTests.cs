using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Git;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>What is pointed out before publishing (ADR-MDA-087).</summary>
public sealed class PublicationScannerTests
{
    private static IReadOnlyList<PublicationFinding> Scan(string line) =>
        Scan(new GitOutgoingDto(["a.txt"], [], 1, "digest"), new GitAddedLine("a.txt", 1, line));

    private static IReadOnlyList<PublicationFinding> Scan(GitOutgoingDto outgoing, params GitAddedLine[] lines)
    {
        var scanner = new PublicationScanner(SqlEngine.Detector);
        foreach (var line in lines)
        {
            scanner.Add(line);
        }

        return scanner.Finish(outgoing);
    }

    [Theory]
    [InlineData("postgres://me:hidden@host/db", "address_password")]
    [InlineData("ALTER USER me PASSWORD 'hidden'", "sql_password")]
    [InlineData("Server=x;Database=y;Password=hidden", "connection_password")]
    [InlineData("Pwd=hidden;Host=x", "connection_password")]
    [InlineData("https://host/path?a=b", null)]
    [InlineData("Server=x;Integrated Security=true", null)]
    public void FindsPasswords(string line, string? rule) => Assert.Equal(rule, Scan(line).SingleOrDefault()?.Rule);

    [Theory]
    [InlineData("a")]
    [InlineData("server=")]
    [InlineData("password ")]
    [InlineData(" ")]
    public void ALineOfMegabytes_IsReadInLinearTime(string piece)
    {
        var line = "password" + string.Concat(Enumerable.Repeat(piece, 2_000_000 / piece.Length));

        var started = System.Diagnostics.Stopwatch.StartNew();
        Scan(line);

        Assert.True(started.Elapsed < TimeSpan.FromSeconds(20), started.Elapsed.ToString());
    }

    [Fact]
    public void ThePasswordInAMessage_IsPointedOutAsTheMessage()
    {
        var finding = Assert.Single(Scan(
            new GitOutgoingDto([], [], 1, "digest"), new GitAddedLine(GitAddedLine.Message, 3, "use postgres://me:hidden@host/db")));

        Assert.Equal((PublicationRisk.Secret, GitAddedLine.Message, 3), (finding.Risk, finding.Path, finding.Line));
    }

    [Fact]
    public void TheMostSeriousFindingsComeFirst_AndTheListIsLimited()
    {
        var data = Enumerable.Range(0, 300).Select(i => $"f{i}.csv").ToArray();

        var findings = Scan(
            new GitOutgoingDto(data, ["b.bin"], 1, "digest"),
            [.. Enumerable.Range(1, 150).Select(i => new GitAddedLine("a.sql", i, "INSERT INTO t VALUES (1);")), new GitAddedLine("a.sql", 151, "postgres://me:hidden@host/db")]);

        Assert.Equal(200, findings.Count);
        Assert.Equal((PublicationRisk.Secret, 151), (findings[0].Risk, findings[0].Line));
        Assert.DoesNotContain(findings, f => f.Risk == PublicationRisk.NotChecked);
    }
}
