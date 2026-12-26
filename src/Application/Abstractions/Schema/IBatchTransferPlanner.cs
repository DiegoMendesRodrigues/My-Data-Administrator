using MyDataAdministrator.Application.Contracts.Transfer;

namespace MyDataAdministrator.Application.Abstractions.Schema;

/// <summary>
/// Plans a batch transfer and its solutions for what the target cannot express (ADR-MDA-073). It runs nothing: the questions
/// about the rows go to <c>probe</c>, which answers with a count, or null when it could not be checked.
/// </summary>
public interface IBatchTransferPlanner
{
    /// <summary>Builds the plan.</summary>
    Task<BatchPlan> PlanAsync(BatchPlanInput input, Func<SchemaProbe, CancellationToken, Task<long?>> probe, CancellationToken cancellationToken);
}
