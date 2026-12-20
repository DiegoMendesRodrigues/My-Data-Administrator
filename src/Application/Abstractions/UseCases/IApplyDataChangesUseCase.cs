using MyDataAdministrator.Application.Contracts.Editing;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Applies the pending changes of a table: all of them in one transaction, or none (RF-MDA-031, ADR-MDA-018).</summary>
public interface IApplyDataChangesUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<DataChangesResultDto>> ExecuteAsync(ApplyDataChangesRequest request, CancellationToken cancellationToken);
}
