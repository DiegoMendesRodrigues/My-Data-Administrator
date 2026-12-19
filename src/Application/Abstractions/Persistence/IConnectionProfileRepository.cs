using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local storage of connection profiles. Never stores secrets.</summary>
public interface IConnectionProfileRepository
{
    /// <summary>Gets a profile; fails with <see cref="ErrorCategory.NotFound"/> when it does not exist.</summary>
    Task<Result<ConnectionProfile>> GetAsync(ConnectionId id, CancellationToken cancellationToken);

    /// <summary>Lists every profile.</summary>
    Task<Result<IReadOnlyList<ConnectionProfile>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds a new profile.</summary>
    Task<Result<Unit>> AddAsync(ConnectionProfile profile, CancellationToken cancellationToken);

    /// <summary>Saves the changes of an existing profile; fails with <see cref="ErrorCategory.NotFound"/> when it does not exist.</summary>
    Task<Result<Unit>> UpdateAsync(ConnectionProfile profile, CancellationToken cancellationToken);

    /// <summary>Deletes a profile; deleting a missing profile fails with <see cref="ErrorCategory.NotFound"/>.</summary>
    Task<Result<Unit>> DeleteAsync(ConnectionId id, CancellationToken cancellationToken);
}
