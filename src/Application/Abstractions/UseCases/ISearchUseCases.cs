using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>
/// Finds objects by name, or by the text of their definition, in the whole database of a session (RF-MDA-016). It opens a
/// session of its own, so that the editor is not held, and only reads.
/// </summary>
public interface ISearchObjectsUseCase
{
    /// <summary>Executes the use case.</summary>
    Task<Result<ObjectSearchDto>> ExecuteAsync(ObjectSearchRequest request, CancellationToken cancellationToken);
}

/// <summary>Finds a text in the rows of the tables of a database (RF-MDA-016), one table at a time, reading only.</summary>
public interface ISearchDataUseCase
{
    /// <summary>The tables a search would read, with the estimate of rows when the catalog has one.</summary>
    Task<Result<DataSearchPlanDto>> PlanAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Searches. <paramref name="found"/> receives the findings of each table as it is read; the result has them all. A
    /// cancellation gives a successful, partial result.
    /// </summary>
    Task<Result<DataSearchDto>> ExecuteAsync(
        DataSearchRequest request,
        IProgress<OperationProgress>? progress,
        IProgress<IReadOnlyList<DataFindingDto>>? found,
        CancellationToken cancellationToken);
}
