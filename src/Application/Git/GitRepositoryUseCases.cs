using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Situation, stage and history (ADR-MDA-086).</summary>
internal sealed class GitRepositoryUseCases(
    IGitClient git,
    IProjectRepository projects,
    IPreferenceRepository preferences,
    IProjectFileStore files) : IGitRepositoryUseCases
{
    private readonly GitProject _project = new(git, projects, preferences);

    public async Task<Result<string>> GetFolderAsync(CancellationToken cancellationToken)
    {
        var folder = await preferences.GetAsync(GitProject.FolderKey, cancellationToken).ConfigureAwait(false);
        return folder.IsFailure ? folder.Error! : folder.Value ?? string.Empty;
    }

    public Task<Result<Unit>> SetFolderAsync(string folder, CancellationToken cancellationToken) =>
        preferences.SetAsync(GitProject.FolderKey, folder.Trim(), cancellationToken);

    public async Task<Result<GitOverviewDto>> GetAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var installation = await _project.InstallationAsync(cancellationToken).ConfigureAwait(false);
        if (installation.IsFailure)
        {
            var state = installation.Error!.Code switch
            {
                "git.not_found" => GitState.NotInstalled,
                "git.unsupported_version" => GitState.UnsupportedVersion,
                _ => (GitState?)null,
            };
            return state is { } known
                ? new GitOverviewDto(new GitRepositoryDto(known, string.Empty, [], null, false), null)
                : installation.Error;
        }

        return await _project.InAsync<GitOverviewDto>(
            projectId,
            async location =>
            {
                var repository = await git.InspectAsync(location, cancellationToken).ConfigureAwait(false);
                if (repository.IsFailure)
                {
                    return repository.Error!;
                }

                var found = repository.Value with { Version = installation.Value.Version };
                if (found.State != GitState.Ready)
                {
                    return new GitOverviewDto(found, null);
                }

                var status = await git.GetStatusAsync(location, cancellationToken).ConfigureAwait(false);
                return status.IsFailure ? status.Error! : new GitOverviewDto(found, status.Value);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> InitAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(projectId, l => git.InitAsync(l, cancellationToken), cancellationToken);

    public async Task<Result<Unit>> TrustAsync(Guid projectId, string configurationHash, CancellationToken cancellationToken) =>
        await projects.SetTrustedConfigurationAsync(projectId, configurationHash, cancellationToken).ConfigureAwait(false);

    public Task<Result<GitDiffDto>> GetDiffAsync(Guid projectId, GitDiffRequest request, CancellationToken cancellationToken) =>
        _project.InAsync(projectId, l => git.GetDiffAsync(l, request, cancellationToken), cancellationToken);

    public Task<Result<Unit>> StageAsync(Guid projectId, IReadOnlyList<string> paths, bool stage, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            l => stage ? git.StageAsync(l, paths, cancellationToken) : git.UnstageAsync(l, paths, cancellationToken),
            cancellationToken);

    public Task<Result<Unit>> DiscardAsync(Guid projectId, IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                var status = await git.GetStatusAsync(location, cancellationToken).ConfigureAwait(false);
                if (status.IsFailure)
                {
                    return status.Error!;
                }

                var unknown = status.Value.Changes.Where(c => c.Untracked && paths.Contains(c.Path)).Select(c => c.Path).ToHashSet();
                foreach (var path in unknown)
                {
                    var deleted = await files.DeleteAsync(location.Root, path, cancellationToken).ConfigureAwait(false);
                    if (deleted.IsFailure)
                    {
                        return deleted;
                    }
                }

                var tracked = paths.Where(p => !unknown.Contains(p)).ToArray();
                return tracked.Length == 0
                    ? Result.Success()
                    : await git.DiscardAsync(location, tracked, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    public Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(Guid projectId, string? path, int skip, CancellationToken cancellationToken) =>
        _project.InAsync(projectId, l => git.LogAsync(l, path, skip, cancellationToken), cancellationToken);

    public Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(Guid projectId, string commit, CancellationToken cancellationToken) =>
        _project.InAsync(projectId, l => git.GetCommitFilesAsync(l, commit, cancellationToken), cancellationToken);

    public Task<Result<Unit>> RestoreAsync(Guid projectId, string commit, string path, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                // Written through the store of the project, which refuses links and paths outside it.
                var content = await git.ReadFileAsync(location, commit, path, cancellationToken).ConfigureAwait(false);
                return content.IsFailure
                    ? content.Error!
                    : await files.WriteFileAsync(location.Root, path, content.Value, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
}
