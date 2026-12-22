using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The plan of a statement never runs it (ADR-MDA-044).</summary>
public sealed class MonitoringProviderTests
{
    [Theory]
    [InlineData("ANALYZE DELETE FROM t")]
    [InlineData("analyze verbose delete from t")]
    [InlineData("(ANALYZE) DELETE FROM t")]
    [InlineData("( ANALYZE true, BUFFERS ) DELETE FROM t")]
    [InlineData("(\"analyze\") DELETE FROM t")]
    [InlineData("(/* c */ ANALYZE) DELETE FROM t")]
    [InlineData("FORMAT=TREE DELETE FROM t")]
    [InlineData("EXTENDED SELECT 1")]
    public void PlanScript_RefusesAnOptionInFrontOfTheStatement(string statement)
    {
        foreach (var flavor in new[] { MonitorFlavor.PostgreSql, MonitorFlavor.MySql, MonitorFlavor.MariaDb })
        {
            Assert.Equal("monitor.plan_not_plannable", new RelationalMonitoringProvider(flavor).BuildPlanScript(statement).Error!.Code);
        }
    }

    [Theory]
    [InlineData("select 1;", "EXPLAIN select 1")]
    [InlineData("(SELECT 1) UNION (SELECT 2)", "EXPLAIN (SELECT 1) UNION (SELECT 2)")]
    [InlineData("DELETE FROM t", "EXPLAIN DELETE FROM t")]
    public void PlanScript_OnlyPlansTheStatement(string statement, string expected) =>
        Assert.Equal(expected, new RelationalMonitoringProvider(MonitorFlavor.PostgreSql).BuildPlanScript(statement).Value.Plan.Text);
}
