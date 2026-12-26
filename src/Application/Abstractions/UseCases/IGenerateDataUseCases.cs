using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Plans a batch and shows the first rows of each table. It only reads (RF-MDA-036, ADR-MDA-077).</summary>
public interface IPreviewGeneratedDataUseCase
{
    /// <summary>Analyses the tables and builds the preview.</summary>
    Task<Result<GenerationPreviewDto>> ExecuteAsync(
        GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Writes the fictitious rows (ADR-MDA-077). The first call only asks; the second, with the token, inserts. It never changes nor
/// deletes a row.
/// </summary>
public interface IGenerateDataUseCase
{
    /// <summary>Asks for confirmation, or writes the rows.</summary>
    Task<Result<GenerationReportDto>> ExecuteAsync(
        GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}
