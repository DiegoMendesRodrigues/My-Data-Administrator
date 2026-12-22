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
