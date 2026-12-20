using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Exports a table, a view or the result of a single read statement to a file, by streaming (RF-MDA-031).</summary>
public interface IExportDataUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ExportReportDto>> ExecuteAsync(
        ExportRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken);
}
