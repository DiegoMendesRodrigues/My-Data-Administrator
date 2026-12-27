using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Favorite database objects (RF-MDA-017). They stay on this machine: they would tell the names of objects if published.</summary>
public interface IFavoriteUseCases
{
    /// <summary>Every favorite, by folder and label.</summary>
    Task<Result<IReadOnlyList<FavoriteDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds a favorite, or changes the label and folder of the one with the same id.</summary>
    Task<Result<Unit>> SaveAsync(FavoriteDto favorite, CancellationToken cancellationToken);

    /// <summary>Removes a favorite.</summary>
    Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Marked lines of the scripts of projects (RF-MDA-027).</summary>
public interface IBookmarkUseCases
{
    /// <summary>The bookmarks of a project, by path and line.</summary>
    Task<Result<IReadOnlyList<BookmarkDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Replaces the bookmarks of one file.</summary>
    Task<Result<Unit>> ReplaceFileAsync(Guid projectId, string path, IReadOnlyList<BookmarkDto> bookmarks, CancellationToken cancellationToken);
}
