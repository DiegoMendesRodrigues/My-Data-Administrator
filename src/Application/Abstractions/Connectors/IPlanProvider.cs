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
    IReadOnlyList<PlanNode> Children)
{
    /// <summary>Rows the step returned in one run of it, when the statement was measured (ADR-MDA-068).</summary>
    public double? ActualRows { get; init; }

    /// <summary>Time of one run of the step with its children, in milliseconds, when measured.</summary>
    public double? ActualMilliseconds { get; init; }

    /// <summary>Times the step ran, when measured.</summary>
    public double? Loops { get; init; }
}

/// <summary>A named value of a plan step.</summary>
/// <param name="Name">Name, as the server writes it.</param>
/// <param name="Value">Value.</param>
public sealed record PlanDetail(string Name, string Value);

/// <summary>
/// The plan of a statement as a tree (RF-MDA-052, ADR-MDA-066). The connector writes the commands and reads the answer of
/// its own database. Only <see cref="BuildMeasuredPlan"/> makes the server run the statement (ADR-MDA-068).
/// </summary>
public interface IPlanProvider
{
    /// <summary>Where the plan comes from.</summary>
    string Origin { get; }

    /// <summary>
    /// The provider for the server actually reached, when the connector is used against a compatible server that asks in
    /// another way (a MariaDB server through the MySQL connector).
    /// </summary>
    IPlanProvider ForServer(string? serverVersion) => this;

    /// <summary>The commands that ask for the estimated plan of one statement.</summary>
    Result<PlanScript> BuildEstimatedPlan(string statement);

    /// <summary>Where the measured plan comes from, or <c>null</c> when the database cannot measure one.</summary>
    string? MeasuredOrigin => null;

    /// <summary>
    /// The commands that <b>run</b> one statement and answer with its plan and what each step really did. The caller accepts
    /// only reads and always rolls the transaction back.
    /// </summary>
    Result<PlanScript> BuildMeasuredPlan(string statement) =>
        Error.Unsupported("monitor.measure_unsupported", "This database cannot measure a plan.");

    /// <summary>
    /// Reads the answer: the column names and the values of the last result set, as text. <c>null</c> when something the
    /// tree needs is missing: the answer is then shown as it came, never as part of a tree.
    /// </summary>
    PlanNode? Parse(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string?>> rows);
}
