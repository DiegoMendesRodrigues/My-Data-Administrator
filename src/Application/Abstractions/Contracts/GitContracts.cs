namespace MyDataAdministrator.Application.Contracts.Git;

/// <summary>Whether Git may work on a project (ADR-MDA-086 and ADR-MDA-087).</summary>
public enum GitState
{
    /// <summary>It works.</summary>
    Ready,

    /// <summary>Git was not found.</summary>
    NotInstalled,

    /// <summary>The installed Git is too old.</summary>
    UnsupportedVersion,

    /// <summary>The folder of the project is not the root of a repository.</summary>
    NotARepository,

    /// <summary>The local configuration would run programs or change where data goes.</summary>
    BlockedConfiguration,

    /// <summary>The folder belongs to another user.</summary>
    OwnedByOther,
}

/// <summary>The Git found on this machine.</summary>
public sealed record GitInstallationDto(string Executable, string Version);

/// <summary>A repository as a place to work: the program and the root of the project.</summary>
/// <param name="Executable">Full path of Git.</param>
/// <param name="Root">Full path of the project.</param>
/// <param name="TrustedHash">The blocked configuration the user accepted, or null.</param>
public sealed record GitLocation(string Executable, string Root, string? TrustedHash = null);

/// <summary>What was found when looking at a project.</summary>
/// <param name="State">Whether Git may work.</param>
/// <param name="Version">Version of Git, or empty.</param>
/// <param name="BlockedEntries">The local configuration that blocks it, as <c>key = value</c>.</param>
/// <param name="ConfigurationHash">Hash of the blocked entries, to trust them; null when they can never be trusted.</param>
/// <param name="HasHooks">Whether the repository has hooks, which never run.</param>
public sealed record GitRepositoryDto(
    GitState State, string Version, IReadOnlyList<string> BlockedEntries, string? ConfigurationHash, bool HasHooks);

/// <summary>What Git is doing when a command stopped in the middle.</summary>
public enum GitOperation
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>A merge waits for conflicts or for its commit.</summary>
    Merge,

    /// <summary>A rebase started outside the application.</summary>
    Rebase,

    /// <summary>A cherry-pick started outside the application.</summary>
    CherryPick,

    /// <summary>A revert started outside the application.</summary>
    Revert,

    /// <summary>A bisect started outside the application.</summary>
    Bisect,
}

/// <summary>A changed file.</summary>
/// <param name="Path">Path from the root, with <c>/</c>.</param>
/// <param name="OldPath">Path before a rename, or null.</param>
/// <param name="Index">Letter of the stage, or a space.</param>
/// <param name="Work">Letter of the working folder, or a space.</param>
/// <param name="Conflict">Whether it waits to be resolved.</param>
public sealed record GitFileChange(string Path, string? OldPath, char Index, char Work, bool Conflict)
{
    /// <summary>Whether Git does not know the file yet.</summary>
    public bool Untracked => Work == '?';
}

/// <summary>A remote; the address never carries a password.</summary>
public sealed record GitRemote(string Name, string Url);

/// <summary>The situation of a repository.</summary>
public sealed record GitStatusDto(
    string Branch, bool Detached, bool HasCommits, string? Upstream, int Ahead, int Behind, GitOperation Operation,
    IReadOnlyList<GitFileChange> Changes, IReadOnlyList<GitRemote> Remotes);

/// <summary>Which difference is wanted.</summary>
/// <param name="Path">The file.</param>
/// <param name="Staged">Stage against the last commit, instead of the folder against the stage.</param>
/// <param name="Commit">The commit whose change is wanted, or null.</param>
public sealed record GitDiffRequest(string Path, bool Staged, string? Commit = null);

/// <summary>A difference in the unified format.</summary>
public sealed record GitDiffDto(string Text, bool Truncated);

/// <summary>A commit of the history.</summary>
public sealed record GitCommitDto(string Hash, string Author, DateTimeOffset When, string Subject);

/// <summary>A file of a commit.</summary>
public sealed record GitCommitFileDto(char Status, string Path, string? OldPath);

/// <summary>A branch.</summary>
public sealed record GitBranchDto(string Name, bool IsRemote, bool IsCurrent, string? Upstream);

/// <summary>What a clone brought, shown before any file is written.</summary>
/// <param name="TemporaryFolder">Where it waits.</param>
/// <param name="Folder">Where it goes.</param>
/// <param name="Files">Number of files.</param>
/// <param name="Bytes">Their size.</param>
/// <param name="Links">Symbolic links, written as text files.</param>
/// <param name="Submodules">Submodules, not fetched.</param>
/// <param name="InvalidNames">Names this system does not accept.</param>
public sealed record GitCloneDto(
    string TemporaryFolder, string Folder, int Files, long Bytes, IReadOnlyList<string> Links, IReadOnlyList<string> Submodules,
    IReadOnlyList<string> InvalidNames);

/// <summary>A line added by what is about to be committed or pushed.</summary>
public sealed record GitAddedLine(string Path, int Line, string Text)
{
    /// <summary>The path of the lines that come from the message of a commit; no file has a name with a line break in this list.</summary>
    public const string Message = "\n";
}

/// <summary>What is about to leave: the files, what could not be read and a digest of the whole difference. The added lines are handed over as they are read.</summary>
public sealed record GitOutgoingDto(IReadOnlyList<string> Files, IReadOnlyList<string> NotRead, int Commits, string Digest);

/// <summary>How serious a finding of the publication check is.</summary>
public enum PublicationRisk
{
    /// <summary>Very likely a secret.</summary>
    Secret,

    /// <summary>A command that may carry a credential.</summary>
    Credential,

    /// <summary>What may be data.</summary>
    Data,

    /// <summary>What was not read.</summary>
    NotChecked,
}

/// <summary>One finding; the value found is never kept.</summary>
public sealed record PublicationFinding(PublicationRisk Risk, string Path, int Line, string Rule);
