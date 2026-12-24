using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.IntegrationTests;

/// <summary>Asks a real database for a plan and reads it with the connector, the way the application does (ADR-MDA-066).</summary>
internal static class PlanProbe
{
    public static Task<PlanNode> ExplainAsync(IDatabaseConnector connector, IDatabaseSession session, string statement, CancellationToken cancellationToken) =>
        ReadAsync(connector, session, connector.Plans!.BuildEstimatedPlan(statement).Value, cancellationToken);

    /// <summary>The same for the plan that runs the statement (ADR-MDA-068).</summary>
    public static Task<PlanNode> MeasureAsync(IDatabaseConnector connector, IDatabaseSession session, string statement, CancellationToken cancellationToken) =>
        ReadAsync(connector, session, connector.Plans!.BuildMeasuredPlan(statement).Value, cancellationToken);

    private static async Task<PlanNode> ReadAsync(IDatabaseConnector connector, IDatabaseSession session, PlanScript script, CancellationToken cancellationToken)
    {
        var plans = connector.Plans!;
        foreach (var before in script.Before)
        {
            var prepared = await connector.QueryExecutor.ExecuteAsync(session, before, null, cancellationToken);
            Assert.True(prepared.IsSuccess, prepared.Error?.Message);
        }

        var run = await connector.QueryExecutor.ExecuteAsync(session, script.Plan, null, cancellationToken);
        Assert.True(run.IsSuccess, run.Error?.Message);
        var set = run.Value.ResultSets[^1];
        var rows = new List<IReadOnlyList<string?>>();
        await foreach (var row in set.Rows.WithCancellation(cancellationToken))
        {
            rows.Add([.. row.Select(v => v is null or DBNull ? null : Convert.ToString(v, CultureInfo.InvariantCulture))]);
        }

        foreach (var after in script.After)
        {
            await connector.QueryExecutor.ExecuteAsync(session, after, null, cancellationToken);
        }

        var tree = plans.Parse([.. set.Columns.Select(c => c.Name)], rows);
        Assert.True(tree is not null, "The plan was not read as a tree:\n" + string.Join('\n', rows.Select(r => string.Join(" | ", r))));
        return tree!;
    }

    /// <summary>Every step, the root included.</summary>
    public static IEnumerable<PlanNode> All(PlanNode node) => new[] { node }.Concat(node.Children.SelectMany(All));
}
