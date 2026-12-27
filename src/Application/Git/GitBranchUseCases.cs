using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Branches and remotes.</summary>
internal sealed class GitBranchUseCases(IGitClient git, IProjectRepository projects, IPreferenceRepository preferences)
    : IGitBranchUseCases
{
    private readonly GitProject _project = new(git, projects, preferences);

    public Task<Result<IReadOnlyList<GitBranchDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync(projectId, l => git.GetBranchesAsync(l, cancellationToken), cancellationToken);

    public Task<Result<Unit>> SwitchAsync(Guid projectId, GitBranchDto branch, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            l => branch.IsRemote
                ? git.SwitchAsync(l, branch.Name[(branch.Name.IndexOf('/', StringComparison.Ordinal) + 1)..], create: true, branch.Name, cancellationToken)
                : git.SwitchAsync(l, branch.Name, create: false, follow: null, cancellationToken),
            cancellationToken);

    public Task<Result<Unit>> CreateAsync(Guid projectId, string name, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.SwitchAsync(l, name.Trim(), create: true, follow: null, cancellationToken), cancellationToken);

    public Task<Result<Unit>> DeleteAsync(Guid projectId, string name, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.DeleteBranchAsync(l, name, cancellationToken), cancellationToken);

    public Task<Result<Unit>> MergeAsync(Guid projectId, string name, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.MergeAsync(l, name, onlyForward: false, cancellationToken), cancellationToken);

    public Task<Result<Unit>> SetRemoteAsync(Guid projectId, string address, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async l =>
            {
                var status = await git.GetStatusAsync(l, cancellationToken).ConfigureAwait(false);
                if (status.IsFailure)
                {
                    return status.Error!;
                }

                var url = address.Trim();
                var origin = status.Value.Remotes.FirstOrDefault(r => r.Name == "origin");
                return origin is null ? await git.AddRemoteAsync(l, "origin", url, cancellationToken).ConfigureAwait(false)
                    : origin.Url == url ? Result.Success()
                    : await git.ReplaceRemoteAsync(l, "origin", url, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
}

/// <summary>A merge stopped by conflicts.</summary>
internal sealed class GitConflictUseCases(
    IGitClient git,
    IProjectRepository projects,
    IPreferenceRepository preferences,
    IProjectFileStore files) : IGitConflictUseCases
{
    private const int MaxChecked = 8 * 1024 * 1024;
    private readonly GitProject _project = new(git, projects, preferences);

    public Task<Result<Unit>> ResolveAsync(Guid projectId, string path, bool mine, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.ResolveAsync(l, path, mine, cancellationToken), cancellationToken);

    public Task<Result<Unit>> MarkResolvedAsync(Guid projectId, string path, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                var full = files.Resolve(location.Root, path);
                if (full.IsFailure)
                {
                    return full.Error!;
                }

                try
                {
                    var file = new FileInfo(full.Value);
                    if (file.Exists && file.Length <= MaxChecked)
                    {
                        var lines = await File.ReadAllLinesAsync(full.Value, cancellationToken).ConfigureAwait(false);
                        if (lines.Any(l => l.StartsWith("<<<<<<< ", StringComparison.Ordinal) || l.StartsWith(">>>>>>> ", StringComparison.Ordinal)))
                        {
                            return Result.Failure(Error.Validation("git.conflict_marks", "The file still has conflict marks."));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Result.Failure(new Error("project.io_failed", "The file could not be read.", ErrorCategory.Dependency));
                }

                return await git.StageAsync(location, [path], cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    public Task<Result<Unit>> ConcludeAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.ConcludeMergeAsync(l, cancellationToken), cancellationToken);

    public Task<Result<Unit>> AbortAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.AbortMergeAsync(l, cancellationToken), cancellationToken);
}
