using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Git;

/// <summary>
/// The installed Git, run without a shell and never trusting the folder (ADR-MDA-086 and ADR-MDA-087). Every operation checks the
/// local configuration first. Messages of Git are never logged.
/// </summary>
public interface IGitClient
{
    /// <summary>Finds Git in a folder chosen by the user or in the system path.</summary>
    Task<Result<GitInstallationDto>> DetectAsync(string? folder, CancellationToken cancellationToken);

    /// <summary>Says whether Git may work on the root.</summary>
    Task<Result<GitRepositoryDto>> InspectAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>Starts a repository with the branch <c>main</c>.</summary>
    Task<Result<Unit>> InitAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>Branch, changes and remotes.</summary>
    Task<Result<GitStatusDto>> GetStatusAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>The difference of one file.</summary>
    Task<Result<GitDiffDto>> GetDiffAsync(GitLocation location, GitDiffRequest request, CancellationToken cancellationToken);

    /// <summary>Puts files on the stage.</summary>
    Task<Result<Unit>> StageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Takes files off the stage.</summary>
    Task<Result<Unit>> UnstageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Returns tracked files to the stage, losing the changes.</summary>
    Task<Result<Unit>> DiscardAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken);

    /// <summary>Commits the stage.</summary>
    Task<Result<Unit>> CommitAsync(GitLocation location, string message, CancellationToken cancellationToken);

    /// <summary>A page of 100 commits of the branch or of a file.</summary>
    Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(GitLocation location, string? path, int skip, CancellationToken cancellationToken);

    /// <summary>The files a commit changed.</summary>
    Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(GitLocation location, string commit, CancellationToken cancellationToken);

    /// <summary>The content of a file in a commit.</summary>
    Task<Result<byte[]>> ReadFileAsync(GitLocation location, string commit, string path, CancellationToken cancellationToken);

    /// <summary>What the stage adds.</summary>
    Task<Result<GitOutgoingDto>> GetStagedAsync(GitLocation location, Action<GitAddedLine> added, CancellationToken cancellationToken);

    /// <summary>What the commits not yet on the remote add.</summary>
    Task<Result<GitOutgoingDto>> GetUnpushedAsync(GitLocation location, string remote, Action<GitAddedLine> added, CancellationToken cancellationToken);

    /// <summary>The one address a push to a remote reaches, as Git resolves it; fails when there is none, more than one or one not accepted.</summary>
    Task<Result<string>> GetPushAddressAsync(GitLocation location, string remote, CancellationToken cancellationToken);

    /// <summary>The commit a revision stands for.</summary>
    Task<Result<string>> ResolveCommitAsync(GitLocation location, string revision, CancellationToken cancellationToken);

    /// <summary>Local and remote branches.</summary>
    Task<Result<IReadOnlyList<GitBranchDto>>> GetBranchesAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>Changes to a branch; a new one starts at the current commit, or follows a remote one.</summary>
    Task<Result<Unit>> SwitchAsync(GitLocation location, string branch, bool create, string? follow, CancellationToken cancellationToken);

    /// <summary>Removes a local branch already merged.</summary>
    Task<Result<Unit>> DeleteBranchAsync(GitLocation location, string branch, CancellationToken cancellationToken);

    /// <summary>Adds a remote with an accepted address.</summary>
    Task<Result<Unit>> AddRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken);

    /// <summary>
    /// Points a remote at another address. What was known of the old one is forgotten, so the check before a push reads
    /// again everything that was never sent to the new one.
    /// </summary>
    Task<Result<Unit>> ReplaceRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken);

    /// <summary>Fetches from a remote.</summary>
    Task<Result<Unit>> FetchAsync(GitLocation location, string remote, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Merges a branch; with <paramref name="onlyForward"/> it fails when a merge commit would be needed.</summary>
    Task<Result<Unit>> MergeAsync(GitLocation location, string branch, bool onlyForward, CancellationToken cancellationToken);

    /// <summary>Sends a branch to a remote. Never forces.</summary>
    Task<Result<Unit>> PushAsync(GitLocation location, string remote, string branch, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Resolves a conflict with one of the two versions.</summary>
    Task<Result<Unit>> ResolveAsync(GitLocation location, string path, bool mine, CancellationToken cancellationToken);

    /// <summary>Commits a merge whose conflicts are resolved.</summary>
    Task<Result<Unit>> ConcludeMergeAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>Gives up a merge.</summary>
    Task<Result<Unit>> AbortMergeAsync(GitLocation location, CancellationToken cancellationToken);

    /// <summary>Downloads into a temporary folder beside <paramref name="folder"/>, without writing the files.</summary>
    Task<Result<GitCloneDto>> CloneAsync(string executable, string url, string folder, Action<string>? progress, CancellationToken cancellationToken);

    /// <summary>Writes the files of a clone and moves it to its folder.</summary>
    Task<Result<Unit>> FinishCloneAsync(string executable, GitCloneDto clone, CancellationToken cancellationToken);

    /// <summary>Removes the temporary folder of a clone given up.</summary>
    Task<Result<Unit>> DiscardCloneAsync(GitCloneDto clone, CancellationToken cancellationToken);
}
