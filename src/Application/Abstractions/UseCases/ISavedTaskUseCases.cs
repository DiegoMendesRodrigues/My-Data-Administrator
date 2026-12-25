using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>The saved tasks of a connection (ADR-MDA-071).</summary>
public interface ISavedTaskUseCases
{
    /// <summary>The tasks of a connection.</summary>
    Task<Result<IReadOnlyList<SavedTaskDto>>> ListAsync(Guid connectionId, CancellationToken cancellationToken);

    /// <summary>Saves a task; text that looks like it carries a credential is refused.</summary>
    Task<Result<SavedTaskDto>> SaveAsync(SavedTaskDto task, CancellationToken cancellationToken);

    /// <summary>Removes a task.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
