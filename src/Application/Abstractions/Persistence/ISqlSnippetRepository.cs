using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>The code templates of the user, in the local database.</summary>
public interface ISqlSnippetRepository
{
    /// <summary>Every template, by abbreviation.</summary>
    Task<Result<IReadOnlyList<UserSnippet>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds the template, or replaces the one with the same identifier.</summary>
    Task<Result<Unit>> SaveAsync(UserSnippet snippet, CancellationToken cancellationToken);

    /// <summary>Removes a template; removing one that does not exist succeeds.</summary>
    Task<Result<Unit>> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
