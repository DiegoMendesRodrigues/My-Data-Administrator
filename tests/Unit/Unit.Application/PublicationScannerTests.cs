using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Git;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>What is pointed out before publishing (ADR-MDA-087).</summary>
public sealed class PublicationScannerTests
{
    private static IReadOnlyList<PublicationFinding> Scan(string line) =>
        PublicationScanner.Scan(new GitOutgoingDto([new GitAddedLine("a.txt", 1, line)], ["a.txt"], [], 1, "digest"), SqlEngine.Detector);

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
        var outgoing = new GitOutgoingDto([new GitAddedLine(GitAddedLine.Message, 3, "use postgres://me:hidden@host/db")], [], [], 1, "digest");

        var finding = Assert.Single(PublicationScanner.Scan(outgoing, SqlEngine.Detector));

        Assert.Equal((PublicationRisk.Secret, GitAddedLine.Message, 3), (finding.Risk, finding.Path, finding.Line));
    }
}
