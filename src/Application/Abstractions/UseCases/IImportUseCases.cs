using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads the first rows of a file and suggests a mapping (RF-MDA-032).</summary>
public interface IPreviewImportUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ImportPreviewDto>> ExecuteAsync(ImportPreviewRequest request, CancellationToken cancellationToken);
}

/// <summary>Imports a file into a table: analysis and confirmation first, then one transaction (RF-MDA-032, ADR-MDA-019).</summary>
public interface IImportDataUseCase
{
    /// <summary>Executes the use case; without a token it only analyses the file.</summary>
    Task<Result<ImportReportDto>> ExecuteAsync(ImportRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>Saves the report of an import as TXT, CSV or XLSX (RF-MDA-032).</summary>
public interface IExportImportReportUseCase
{
    /// <summary>Reads the imported file again and writes one line per row; refuses a file that changed since.</summary>
    Task<Result<Unit>> ExecuteAsync(ImportReportExportRequest request, CancellationToken cancellationToken);
}
