using Microsoft.Extensions.Time.Testing;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Engines.Security;

namespace MyDataAdministrator.UnitTests.Security;

/// <summary>The decision table of ADR-MDA-015 (RF-MDA-014, RN-MDA-002, RN-MDA-003).</summary>
public sealed class RiskEvaluatorTests
{
    private static readonly SqlRiskFacts NoRisk = new(StatementRisk.None, null);
    private static readonly SqlRiskFacts Destructive = new(StatementRisk.Destructive, "ORDERS");

    private static RiskAssessment Evaluate(StatementIntent intent, SqlRiskFacts facts, EnvironmentKind environment, bool readOnly = false) =>
        new RiskEvaluator().Evaluate(new RiskRequest(intent, facts, environment, readOnly));

    [Theory]
    [InlineData(EnvironmentKind.Local)]
    [InlineData(EnvironmentKind.Development)]
    [InlineData(EnvironmentKind.Test)]
    [InlineData(EnvironmentKind.Staging)]
    [InlineData(EnvironmentKind.Production)]
    public void Reads_AreAlwaysAllowed(EnvironmentKind environment)
    {
        Assert.Equal(RiskDecision.Allow, Evaluate(StatementIntent.Read, NoRisk, environment).Decision);
        Assert.Equal(RiskDecision.Allow, Evaluate(StatementIntent.Read, NoRisk, environment, readOnly: true).Decision);
    }

    [Theory]
    [InlineData(StatementIntent.Write)]
    [InlineData(StatementIntent.SchemaChange)]
    [InlineData(StatementIntent.Administrative)]
    [InlineData(StatementIntent.Unknown)]
    public void ReadOnlyConnections_BlockEverythingThatIsNotARead(StatementIntent intent)
    {
        foreach (var environment in Enum.GetValues<EnvironmentKind>())
        {
            Assert.Equal(RiskDecision.Block, Evaluate(intent, NoRisk, environment, readOnly: true).Decision);
            Assert.Equal(RiskDecision.Block, Evaluate(intent, Destructive, environment, readOnly: true).Decision);
        }
    }

    [Theory]
    [InlineData(StatementIntent.Write)]
    [InlineData(StatementIntent.SchemaChange)]
    [InlineData(StatementIntent.Administrative)]
    [InlineData(StatementIntent.Unknown)]
    public void OrdinaryChanges_AskOnlyInProduction(StatementIntent intent)
    {
        Assert.Equal(RiskDecision.Confirm, Evaluate(intent, NoRisk, EnvironmentKind.Production).Decision);
        foreach (var environment in new[] { EnvironmentKind.Local, EnvironmentKind.Development, EnvironmentKind.Test, EnvironmentKind.Staging })
        {
            Assert.Equal(RiskDecision.Allow, Evaluate(intent, NoRisk, environment).Decision);
        }
    }

    [Theory]
    [InlineData(StatementIntent.Write)]
    [InlineData(StatementIntent.SchemaChange)]
    public void DestructiveCommands_AlwaysAsk_InEveryEnvironment(StatementIntent intent)
    {
        foreach (var environment in Enum.GetValues<EnvironmentKind>())
        {
            var assessment = Evaluate(intent, Destructive, environment);
            Assert.Equal(RiskDecision.Confirm, assessment.Decision);
            Assert.Equal("ORDERS", assessment.Target);
        }
    }
}

/// <summary>Single-use confirmation tokens (ADR-MDA-015).</summary>
public sealed class ConfirmationTokensTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly Guid _session = Guid.NewGuid();

    private ConfirmationTokens Tokens() => new(_time);

    [Fact]
    public void Token_WorksOnce_ForTheSameSessionAndText()
    {
        var tokens = Tokens();
        var ticket = tokens.Issue(_session, "HASH");

        Assert.True(tokens.TryConsume(ticket.Token, _session, "HASH"));
        Assert.False(tokens.TryConsume(ticket.Token, _session, "HASH"));
    }

    [Fact]
    public void Token_IsRefused_ForAnotherTextOrSession_AndThenIsGone()
    {
        var tokens = Tokens();
        var other = tokens.Issue(_session, "HASH");
        Assert.False(tokens.TryConsume(other.Token, _session, "OTHER-HASH"));
        Assert.False(tokens.TryConsume(other.Token, _session, "HASH"));

        var wrongSession = tokens.Issue(_session, "HASH");
        Assert.False(tokens.TryConsume(wrongSession.Token, Guid.NewGuid(), "HASH"));
    }

    [Fact]
    public void Token_Expires()
    {
        var tokens = Tokens();
        var ticket = tokens.Issue(_session, "HASH");

        _time.Advance(ConfirmationTokens.Lifetime + TimeSpan.FromSeconds(1));

        Assert.False(tokens.TryConsume(ticket.Token, _session, "HASH"));
    }

    [Fact]
    public void UnknownOrEmptyToken_IsRefused_AndTokensAreUnique()
    {
        var tokens = Tokens();
        Assert.False(tokens.TryConsume("", _session, "HASH"));
        Assert.False(tokens.TryConsume("nope", _session, "HASH"));
        Assert.NotEqual(tokens.Issue(_session, "HASH").Token, tokens.Issue(_session, "HASH").Token);
    }
}
