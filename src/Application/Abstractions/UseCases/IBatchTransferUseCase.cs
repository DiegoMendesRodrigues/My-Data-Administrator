using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>
/// Creates and fills several tables in another open session: analysis with a plan of solutions and confirmation first, then one
/// transaction per unit (RF-MDA-044, ADR-MDA-073). Needs transactional DDL on the target.
/// </summary>
public interface IBatchTransferUseCase
{
    /// <summary>Without a token it only analyses.</summary>
    Task<Result<BatchTransferReportDto>> ExecuteAsync(BatchTransferRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}
