using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.Persistence;

/// <summary>Local record of the projects of this machine (ADR-MDA-085).</summary>
public interface IProjectRepository
{
    /// <summary>Every project, the last opened first.</summary>
    Task<Result<IReadOnlyList<ProjectDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds the project, or updates the one with the same id.</summary>
    Task<Result<Unit>> SaveAsync(ProjectDto project, CancellationToken cancellationToken);

    /// <summary>Forgets a project and everything local about it; never touches the folder.</summary>
    Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Which connection each alias of a project stands for.</summary>
    Task<Result<IReadOnlyDictionary<string, ConnectionId>>> GetLinksAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Sets or, with null, removes the connection of an alias.</summary>
    Task<Result<Unit>> SetLinkAsync(Guid projectId, string alias, ConnectionId? connectionId, CancellationToken cancellationToken);

    /// <summary>The hash of the Git configuration the user trusted for a project, or null (ADR-MDA-087).</summary>
    Task<Result<string?>> GetTrustedConfigurationAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Remembers, or with null forgets, the trusted Git configuration of a project.</summary>
    Task<Result<Unit>> SetTrustedConfigurationAsync(Guid projectId, string? hash, CancellationToken cancellationToken);
}

/// <summary>Local storage of favorite database objects.</summary>
public interface IFavoriteRepository
{
    /// <summary>Every favorite, by folder and label.</summary>
    Task<Result<IReadOnlyList<FavoriteDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds the favorite, or updates the one with the same id.</summary>
    Task<Result<Unit>> SaveAsync(FavoriteDto favorite, CancellationToken cancellationToken);

    /// <summary>Removes a favorite.</summary>
    Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Local storage of the marked lines of the scripts of projects.</summary>
public interface IScriptBookmarkRepository
{
    /// <summary>The bookmarks of a project, by path and line.</summary>
    Task<Result<IReadOnlyList<BookmarkDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Replaces every bookmark of one file.</summary>
    Task<Result<Unit>> ReplaceFileAsync(Guid projectId, string path, IReadOnlyList<BookmarkDto> bookmarks, CancellationToken cancellationToken);

    /// <summary>Follows a renamed file or folder; with a null <paramref name="to"/>, removes what was deleted.</summary>
    Task<Result<Unit>> MoveAsync(Guid projectId, string from, string? to, CancellationToken cancellationToken);
}
