using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>One step of an execution plan, the same shape for every database.</summary>
/// <param name="Operation">What the step does, in the words of the server.</param>
/// <param name="ObjectName">Table or other object the step works on.</param>
/// <param name="IndexName">Index used.</param>
/// <param name="EstimatedRows">Rows the server expects; empty when the database does not say.</param>
/// <param name="Cost">Cost of the step with its children, in the units of the server.</param>
/// <param name="Details">Everything else the server said about the step.</param>
/// <param name="Children">The steps that feed this one.</param>
public sealed record PlanNode(
    string Operation,
    string? ObjectName,
    string? IndexName,
    double? EstimatedRows,
    double? Cost,
    IReadOnlyList<PlanDetail> Details,
    IReadOnlyList<PlanNode> Children);

/// <summary>A named value of a plan step.</summary>
/// <param name="Name">Name, as the server writes it.</param>
/// <param name="Value">Value.</param>
public sealed record PlanDetail(string Name, string Value);

/// <summary>
/// The plan of a statement as a tree (RF-MDA-052, ADR-MDA-066). The statement is never run. The connector writes the
/// commands and reads the answer of its own database.
/// </summary>
public interface IPlanProvider
{
    /// <summary>Where the plan comes from.</summary>
    string Origin { get; }

    /// <summary>The commands that ask for the estimated plan of one statement.</summary>
    Result<PlanScript> BuildEstimatedPlan(string statement);

    /// <summary>
    /// Reads the answer: the column names and the values of the last result set, as text. <c>null</c> when something the
    /// tree needs is missing: the answer is then shown as it came, never as part of a tree.
    /// </summary>
    PlanNode? Parse(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string?>> rows);
}
