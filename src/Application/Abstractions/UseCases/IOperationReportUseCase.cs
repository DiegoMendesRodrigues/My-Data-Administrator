using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Saves the report of an operation as text, CSV or XLSX (component C4 of the Phase 11 plan).</summary>
public interface IOperationReportUseCase
{
    /// <summary>Writes the file.</summary>
    Task<Result<Unit>> SaveAsync(OperationReportRequest request, CancellationToken cancellationToken);
}
