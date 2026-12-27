using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Situation of a repository with its changes; <see cref="Status"/> is null while Git may not work.</summary>
public sealed record GitOverviewDto(GitRepositoryDto Repository, GitStatusDto? Status);

/// <summary>What a commit will record, with the findings and the token that confirms exactly it.</summary>
public sealed record GitCommitPreview(IReadOnlyList<string> Files, IReadOnlyList<PublicationFinding> Findings, string Token);

/// <summary>What a push will send, with the findings and the token that confirms exactly it.</summary>
public sealed record GitPushPreview(
    string Remote, string Address, string Branch, int Commits, IReadOnlyList<PublicationFinding> Findings, string Token);

/// <summary>A clone waiting to be written, and the token that confirms it.</summary>
public sealed record GitClonePreview(GitCloneDto Downloaded, string Token);

/// <summary>
/// Git on a project (ADR-MDA-086 and 087, RF-MDA-060 to 066). The screen sends the project id; the folder comes from the local
/// record.
/// </summary>
public interface IGitRepositoryUseCases
{
    /// <summary>The folder of Git chosen by the user, or empty.</summary>
    Task<Result<string>> GetFolderAsync(CancellationToken cancellationToken);

    /// <summary>Remembers the folder of Git.</summary>
    Task<Result<Unit>> SetFolderAsync(string folder, CancellationToken cancellationToken);

    /// <summary>Whether Git works on the project, and its situation.</summary>
    Task<Result<GitOverviewDto>> GetAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Starts a repository in the folder of the project.</summary>
    Task<Result<Unit>> InitAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Trusts the blocked configuration shown to the user, until it changes.</summary>
    Task<Result<Unit>> TrustAsync(Guid projectId, string configurationHash, CancellationToken cancellationToken);

    /// <summary>The difference of one file.</summary>
    Task<Result<GitDiffDto>> GetDiffAsync(Guid projectId, GitDiffRequest request, CancellationToken cancellationToken);

    /// <summary>Puts files on the stage or takes them off.</summary>
    Task<Result<Unit>> StageAsync(Guid projectId, IReadOnlyList<string> paths, bool stage, CancellationToken cancellationToken);

    /// <summary>Loses the changes of files; an unknown file is deleted. The screen confirms first.</summary>
    Task<Result<Unit>> DiscardAsync(Guid projectId, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>A page of the history of the branch or of a file.</summary>
    Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(Guid projectId, string? path, int skip, CancellationToken cancellationToken);

    /// <summary>The files a commit changed.</summary>
    Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(Guid projectId, string commit, CancellationToken cancellationToken);

    /// <summary>Writes over a file the version of a commit. The screen confirms first.</summary>
    Task<Result<Unit>> RestoreAsync(Guid projectId, string commit, string path, CancellationToken cancellationToken);
}

/// <summary>Commits, after checking what would be published.</summary>
public interface IGitCommitUseCase
{
    /// <summary>Reads the stage and says what was found.</summary>
    Task<Result<GitCommitPreview>> PrepareAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Commits what was shown; a changed stage asks again.</summary>
    Task<Result<Unit>> CommitAsync(Guid projectId, string message, string token, CancellationToken cancellationToken);
}

/// <summary>Exchange with remotes.</summary>
public interface IGitSyncUseCase
{
    /// <summary>Fetches from the remote of the branch.</summary>
    Task<Result<Unit>> FetchAsync(Guid projectId, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Fetches and brings in the changes; conflicts fail with <c>git.conflicts</c>.</summary>
    Task<Result<Unit>> PullAsync(Guid projectId, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Reads what a push would send.</summary>
    Task<Result<GitPushPreview>> PreparePushAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Sends what was shown; anything that changed asks again.</summary>
    Task<Result<Unit>> PushAsync(Guid projectId, string token, Action<string>? progress, CancellationToken cancellationToken);
}

/// <summary>Branches and remotes.</summary>
public interface IGitBranchUseCases
{
    /// <summary>Local and remote branches.</summary>
    Task<Result<IReadOnlyList<GitBranchDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Changes to a branch; a remote one gets a local branch that follows it.</summary>
    Task<Result<Unit>> SwitchAsync(Guid projectId, GitBranchDto branch, CancellationToken cancellationToken);

    /// <summary>Creates a branch and changes to it.</summary>
    Task<Result<Unit>> CreateAsync(Guid projectId, string name, CancellationToken cancellationToken);

    /// <summary>Removes a local branch already merged.</summary>
    Task<Result<Unit>> DeleteAsync(Guid projectId, string name, CancellationToken cancellationToken);

    /// <summary>Merges a branch into the current one.</summary>
    Task<Result<Unit>> MergeAsync(Guid projectId, string name, CancellationToken cancellationToken);

    /// <summary>Adds the remote <c>origin</c>.</summary>
    Task<Result<Unit>> SetRemoteAsync(Guid projectId, string address, CancellationToken cancellationToken);
}

/// <summary>A merge stopped by conflicts.</summary>
public interface IGitConflictUseCases
{
    /// <summary>Keeps one of the two versions of a file.</summary>
    Task<Result<Unit>> ResolveAsync(Guid projectId, string path, bool mine, CancellationToken cancellationToken);

    /// <summary>Takes the file as it is in the folder; refused while it has conflict marks.</summary>
    Task<Result<Unit>> MarkResolvedAsync(Guid projectId, string path, CancellationToken cancellationToken);

    /// <summary>Commits the merge.</summary>
    Task<Result<Unit>> ConcludeAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Gives up the merge.</summary>
    Task<Result<Unit>> AbortAsync(Guid projectId, CancellationToken cancellationToken);
}

/// <summary>Clones a repository in two steps, so that nothing is written before the user sees it.</summary>
public interface ICloneRepositoryUseCase
{
    /// <summary>Downloads into a temporary folder.</summary>
    Task<Result<GitClonePreview>> DownloadAsync(
        string address, string folder, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Writes the files and opens the folder as a project.</summary>
    Task<Result<Contracts.Projects.ProjectDto>> FinishAsync(GitClonePreview preview, CancellationToken cancellationToken);

    /// <summary>Gives up and removes the temporary folder.</summary>
    Task<Result<Unit>> DiscardAsync(GitClonePreview preview, CancellationToken cancellationToken);
}
