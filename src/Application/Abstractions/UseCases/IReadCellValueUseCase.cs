using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Reads one whole value that a page of rows showed only in part (ADR-MDA-094). Changes nothing.</summary>
public interface IReadCellValueUseCase
{
    /// <summary>Executes the use case; the row is named by its primary key, as read from the page.</summary>
    Task<Result<object?>> ExecuteAsync(Guid sessionId, string objectId, string column, IReadOnlyList<object?> key, CancellationToken cancellationToken);
}
