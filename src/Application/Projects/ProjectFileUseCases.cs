using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Projects;

/// <summary>Files of a project (ADR-MDA-085): the root comes from the local record, the rules from the file store.</summary>
internal sealed class ProjectFileUseCases(IProjectRepository projects, IProjectFileStore files, IScriptBookmarkRepository bookmarks)
    : IProjectFileUseCases
{
    public Task<Result<ProjectTree>> ListAsync(Guid projectId, CancellationToken cancellationToken) =>
        OnRootAsync(projectId, root => files.ListAsync(root, cancellationToken), cancellationToken);

    public Task<Result<string>> ResolveAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        OnRootAsync(projectId, root => Task.FromResult(files.Resolve(root, path)), cancellationToken);

    public Task<Result<Unit>> CreateFileAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        OnRootAsync(projectId, root => files.CreateFileAsync(root, path, cancellationToken), cancellationToken);

    public Task<Result<Unit>> CreateFolderAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        OnRootAsync(projectId, root => files.CreateFolderAsync(root, path, cancellationToken), cancellationToken);

    public Task<Result<string>> DuplicateAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        OnRootAsync(projectId, root => files.DuplicateAsync(root, path, cancellationToken), cancellationToken);

    public Task<Result<Unit>> RenameAsync(Guid projectId, string from, string to, CancellationToken cancellationToken) =>
        OnRootAsync(
            projectId,
            async root =>
            {
                var renamed = await files.RenameAsync(root, from, to, cancellationToken).ConfigureAwait(false);
                return renamed.IsFailure
                    ? renamed
                    : await FollowAsync(projectId, root, Normalize(from), Normalize(to), cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    public Task<Result<Unit>> DeleteAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        OnRootAsync(
            projectId,
            async root =>
            {
                var deleted = await files.DeleteAsync(root, path, cancellationToken).ConfigureAwait(false);
                return deleted.IsFailure
                    ? deleted
                    : await FollowAsync(projectId, root, Normalize(path), null, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    // Ties and bookmarks go with a renamed file or folder, and leave with a deleted one.
    private async Task<Result<Unit>> FollowAsync(Guid projectId, string root, string from, string? to, CancellationToken cancellationToken)
    {
        var moved = await bookmarks.MoveAsync(projectId, from, to, cancellationToken).ConfigureAwait(false);
        if (moved.IsFailure)
        {
            return moved;
        }

        var manifest = await files.ReadManifestAsync(root, cancellationToken).ConfigureAwait(false);
        if (manifest.IsFailure || manifest.Value.FormatVersion > ProjectManifest.CurrentVersion
            || !manifest.Value.Scripts.Any(s => Moved(s.Path, from, to) != s.Path))
        {
            return Result.Success();
        }

        var scripts = manifest.Value.Scripts
            .Select(s => Moved(s.Path, from, to) is { } path ? s with { Path = path } : null)
            .OfType<ProjectScript>()
            .ToArray();
        return await files.WriteManifestAsync(root, manifest.Value with { Scripts = scripts }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Where <paramref name="path"/> is after <paramref name="from"/> became <paramref name="to"/>; null when deleted.</summary>
    internal static string? Moved(string path, string from, string? to) =>
        path == from ? to
        : path.StartsWith(from + "/", StringComparison.Ordinal) ? (to is null ? null : to + path[from.Length..])
        : path;

    private static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/');

    private async Task<Result<T>> OnRootAsync<T>(Guid projectId, Func<string, Task<Result<T>>> action, CancellationToken cancellationToken)
    {
        var project = await ProjectUseCases.FindAsync(projects, projectId, cancellationToken).ConfigureAwait(false);
        return project.IsFailure ? project.Error! : await action(project.Value.RootPath).ConfigureAwait(false);
    }
}
