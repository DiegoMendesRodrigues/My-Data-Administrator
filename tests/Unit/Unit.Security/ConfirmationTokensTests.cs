using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Engines.Security;

namespace MyDataAdministrator.UnitTests.Security;

/// <summary>The confirmation tokens (ADR-MDA-015): single use, two minutes, bound to the session and to the hash of the text.</summary>
public sealed class ConfirmationTokensTests
{
    private static readonly Guid Session = Guid.NewGuid();

    private readonly FakeTimeProvider _time = new();
    private readonly ConfirmationTokens _tokens;

    public ConfirmationTokensTests() => _tokens = new ConfirmationTokens(_time);

    [Fact]
    public void AToken_IsAcceptedOnce()
    {
        var ticket = _tokens.Issue(Session, "H");

        Assert.True(_tokens.TryConsume(ticket.Token, Session, "H"));
        Assert.False(_tokens.TryConsume(ticket.Token, Session, "H"));
    }

    [Fact]
    public async Task ManyRequestsWithTheSameToken_OnlyOneWins()
    {
        for (var round = 0; round < 50; round++)
        {
            var ticket = _tokens.Issue(Session, "H");
            using var start = new ManualResetEventSlim();
            var tries = Enumerable.Range(0, 8).Select(_ => Task.Run(
                () =>
                {
                    start.Wait();
                    return _tokens.TryConsume(ticket.Token, Session, "H");
                },
                TestContext.Current.CancellationToken)).ToArray();
            start.Set();

            Assert.Single(await Task.WhenAll(tries), won => won);
        }
    }

    [Fact]
    public void TheLimitOfTwoMinutes_IsExact()
    {
        var early = _tokens.Issue(Session, "H");
        var late = _tokens.Issue(Session, "H");
        Assert.Equal(_time.GetUtcNow().AddMinutes(2), early.ExpiresAtUtc);

        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        Assert.True(_tokens.TryConsume(early.Token, Session, "H"));

        _time.Advance(TimeSpan.FromTicks(1));
        Assert.False(_tokens.TryConsume(late.Token, Session, "H"));
    }

    [Fact]
    public void ATokenTriedWithAnotherTextOrSession_IsRefused_AndIsSpent()
    {
        var text = _tokens.Issue(Session, "H");
        Assert.False(_tokens.TryConsume(text.Token, Session, "h"));
        Assert.False(_tokens.TryConsume(text.Token, Session, "H"));

        var session = _tokens.Issue(Session, "H");
        Assert.False(_tokens.TryConsume(session.Token, Guid.NewGuid(), "H"));
        Assert.False(_tokens.TryConsume(session.Token, Session, "H"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0000")]
    public void ATokenThatWasNeverIssued_IsRefused(string? token)
    {
        _tokens.Issue(Session, "H");

        Assert.False(_tokens.TryConsume(token!, Session, "H"));
    }

    [Fact]
    public void IssuingANewToken_KeepsTheOtherOnesThatAreStillValid()
    {
        var first = _tokens.Issue(Session, "A");
        _time.Advance(TimeSpan.FromMinutes(1));
        var second = _tokens.Issue(Session, "B");

        Assert.NotEqual(first.Token, second.Token);
        Assert.True(_tokens.TryConsume(first.Token, Session, "A"));
        Assert.True(_tokens.TryConsume(second.Token, Session, "B"));
    }
}
