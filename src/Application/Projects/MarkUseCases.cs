using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Projects;

/// <summary>Favorites (ADR-MDA-085, RF-MDA-017): one per object of a connection.</summary>
internal sealed class FavoriteUseCases(IFavoriteRepository favorites) : IFavoriteUseCases
{
    internal const int MaxLength = 200;

    public Task<Result<IReadOnlyList<FavoriteDto>>> ListAsync(CancellationToken cancellationToken) => favorites.ListAsync(cancellationToken);

    public async Task<Result<Unit>> SaveAsync(FavoriteDto favorite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(favorite);
        var label = favorite.Label.Trim();
        var folder = favorite.Folder.Trim();
        if (label.Length is 0 or > MaxLength || folder.Length > MaxLength)
        {
            return Result.Failure(Error.Validation("project.name_invalid", "Give a name of up to 200 characters."));
        }

        var existing = await favorites.ListAsync(cancellationToken).ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return existing.Error!;
        }

        var same = existing.Value.FirstOrDefault(f =>
            f.ConnectionId == favorite.ConnectionId && f.Database == favorite.Database && f.ObjectId == favorite.ObjectId);
        if (same is not null && same.Id != favorite.Id)
        {
            return Result.Success();
        }

        return await favorites.SaveAsync(favorite with { Label = label, Folder = folder }, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> RemoveAsync(Guid id, CancellationToken cancellationToken) => favorites.RemoveAsync(id, cancellationToken);
}

/// <summary>Bookmarks (ADR-MDA-085, RF-MDA-027).</summary>
internal sealed class BookmarkUseCases(IScriptBookmarkRepository bookmarks) : IBookmarkUseCases
{
    public Task<Result<IReadOnlyList<BookmarkDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken) =>
        bookmarks.ListAsync(projectId, cancellationToken);

    public Task<Result<Unit>> ReplaceFileAsync(Guid projectId, string path, IReadOnlyList<BookmarkDto> marks, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(marks);
        var kept = marks
            .Take(BookmarkLines.MaxPerFile)
            .Select(m => m with { ProjectId = projectId, Path = path, Label = m.Label.Length > 200 ? m.Label[..200] : m.Label })
            .ToArray();
        return bookmarks.ReplaceFileAsync(projectId, path, kept, cancellationToken);
    }
}
