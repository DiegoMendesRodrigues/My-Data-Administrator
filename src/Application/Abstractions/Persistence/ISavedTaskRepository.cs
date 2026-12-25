using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>The saved tasks of the connections (ADR-MDA-071), deleted with their connection.</summary>
public interface ISavedTaskRepository
{
    /// <summary>The tasks of a connection, by name.</summary>
    Task<Result<IReadOnlyList<SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken);

    /// <summary>Adds or replaces a task.</summary>
    Task<Result<Unit>> SaveAsync(SavedTaskDto task, CancellationToken cancellationToken);

    /// <summary>Removes a task.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
