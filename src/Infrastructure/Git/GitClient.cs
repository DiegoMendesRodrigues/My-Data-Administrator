using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Processes;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>
/// The installed Git (ADR-MDA-086): no shell, clean environment, fixed options and the local configuration checked before every
/// command (ADR-MDA-087). The program name appears nowhere else in the application.
/// </summary>
internal sealed partial class GitClient : IGitClient
{
    private const int TextLimit = 8 * 1024 * 1024;
    private const int DiffLimit = 2 * 1024 * 1024;
    private const int DiffLines = 20_000;
    private const int MaxCloneFiles = 50_000;
    private const long MaxCloneBytes = 2L * 1024 * 1024 * 1024;
    private static readonly Version Minimum = new(2, 34);

    /// <summary>Only for tests: allows a repository in a local folder as a remote.</summary>
    internal bool AllowLocalRemotes { get; init; }

    [GeneratedRegex(@"git version (\d+)\.(\d+)")]
    private static partial Regex VersionText();

    [GeneratedRegex("^[0-9a-f]{4,64}$")]
    private static partial Regex ObjectName();

    public async Task<Result<GitInstallationDto>> DetectAsync(string? folder, CancellationToken cancellationToken)
    {
        var executable = ProgramLocator.Find(["git"], folder, Environment.GetEnvironmentVariable("PATH"), File.Exists, OperatingSystem.IsWindows());
        if (executable is null)
        {
            return Fail("git.not_found", "Git was not found.", ErrorCategory.Dependency);
        }

        var version = await ExecuteAsync(new ProcessRequest { Executable = executable, Arguments = ["--version"], OutputLimit = 1_000 }, cancellationToken)
            .ConfigureAwait(false);
        if (version.IsFailure)
        {
            return version.Error!;
        }

        var match = VersionText().Match(Text(version.Value.Output));
        return match.Success && new Version(Number(match.Groups[1].Value), Number(match.Groups[2].Value)) >= Minimum
            ? new GitInstallationDto(executable, Text(version.Value.Output).Trim()["git version ".Length..])
            : Fail("git.unsupported_version", "The installed Git is too old.", ErrorCategory.Dependency);

        static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    }

    public async Task<Result<GitRepositoryDto>> InspectAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var folder = new DirectoryInfo(Path.Combine(location.Root, ".git"));
        if (!folder.Exists || folder.LinkTarget is not null)
        {
            return new GitRepositoryDto(GitState.NotARepository, string.Empty, [], null, false);
        }

        // What a repository inside the project says is never read by the check below, and cannot be trusted by hash.
        var nested = NestedRepositories(location.Root);
        if (nested.IsFailure)
        {
            return nested.Error!;
        }

        if (nested.Value.Count > 0)
        {
            return new GitRepositoryDto(GitState.BlockedConfiguration, string.Empty, nested.Value, null, false);
        }

        // Before the first command: even reading the configuration would follow them.
        var storage = StorageProblems(location.Root);
        if (storage.IsFailure)
        {
            return storage.Error!;
        }

        if (storage.Value.Count > 0)
        {
            return new GitRepositoryDto(GitState.BlockedConfiguration, string.Empty, storage.Value, null, false);
        }

        var config = await ReadConfigurationAsync(location, cancellationToken).ConfigureAwait(false);
        if (config.IsFailure)
        {
            return config.Error!.Code == "git.owned_by_other"
                ? new GitRepositoryDto(GitState.OwnedByOther, string.Empty, [], null, false)
                : config.Error;
        }

        var hooks = Path.Combine(folder.FullName, "hooks");
        var hasHooks = Directory.Exists(hooks) && Directory.EnumerateFiles(hooks).Any(f => !f.EndsWith(".sample", StringComparison.OrdinalIgnoreCase));
        var blocked = GitConfigGuard.Blocked(config.Value);
        var hash = blocked.Count > 0 ? GitConfigGuard.Hash(blocked) : null;
        if (blocked.Count > 0 && (hash is null || hash != location.TrustedHash))
        {
            var shown = blocked.Select(e => GitUrls.Mask($"{e.Key} = {e.Value}")).ToArray();
            return new GitRepositoryDto(GitState.BlockedConfiguration, string.Empty, shown, hash, hasHooks);
        }

        var top = await RunAsync(location, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);
        if (top.IsFailure)
        {
            return top.Error!.Code == "git.owned_by_other"
                ? new GitRepositoryDto(GitState.OwnedByOther, string.Empty, [], null, hasHooks)
                : top.Error;
        }

        var same = string.Equals(
            Path.GetFullPath(Text(top.Value).Trim()), Path.GetFullPath(location.Root),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        return new GitRepositoryDto(same ? GitState.Ready : GitState.NotARepository, string.Empty, [], hash, hasHooks);
    }

    public async Task<Result<Unit>> InitAsync(GitLocation location, CancellationToken cancellationToken)
    {
        if (Directory.Exists(Path.Combine(location.Root, ".git")))
        {
            return Result.Success();
        }

        var created = await ExecuteAsync(Request(location.Executable, location.Root, [], ["init", "-b", "main", "--template="], write: true), cancellationToken)
            .ConfigureAwait(false);
        return created.IsFailure ? created.Error! : created.Value.ExitCode == 0 ? Result.Success() : Failure(created.Value);
    }

    public async Task<Result<GitStatusDto>> GetStatusAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var config = await ReadConfigurationAsync(location, cancellationToken).ConfigureAwait(false);
        if (config.IsFailure)
        {
            return config.Error!;
        }

        var output = await RunAsync(
            location, ["status", "--porcelain=v2", "--branch", "-z", "--ignore-submodules=all", "--untracked-files=all"], cancellationToken)
            .ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var remotes = config.Value
            .Where(e => e.Key.StartsWith("remote.", StringComparison.OrdinalIgnoreCase) && e.Key.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            .Select(e => new GitRemote(e.Key[7..^4], GitUrls.Mask(e.Value)))
            .DistinctBy(r => r.Name)
            .ToArray();
        return GitParsers.Status(Text(output.Value), Operation(location.Root), remotes);
    }

    private static GitOperation Operation(string root)
    {
        bool Has(string name) => Path.Exists(Path.Combine(root, ".git", name));
        return Has("rebase-merge") || Has("rebase-apply") ? GitOperation.Rebase
            : Has("MERGE_HEAD") ? GitOperation.Merge
            : Has("CHERRY_PICK_HEAD") ? GitOperation.CherryPick
            : Has("REVERT_HEAD") ? GitOperation.Revert
            : Has("BISECT_LOG") ? GitOperation.Bisect
            : GitOperation.None;
    }

    public async Task<Result<GitDiffDto>> GetDiffAsync(GitLocation location, GitDiffRequest request, CancellationToken cancellationToken)
    {
        if (request.Commit is { } named && !ObjectName().IsMatch(named))
        {
            return Fail("git.name_invalid", "The name is not valid.", ErrorCategory.Validation);
        }

        List<string> arguments = request.Commit is { } commit
            ? ["show", "--format=", "--diff-merges=first-parent", "--no-ext-diff", "--no-textconv", "--no-color", "--ignore-submodules=all", commit]
            : ["diff", "--no-ext-diff", "--no-textconv", "--no-color", "--ignore-submodules=all"];
        if (request is { Commit: null, Staged: true })
        {
            arguments.Add("--cached");
        }

        arguments.Add("--");
        arguments.Add(request.Path);
        var output = await RawAsync(location, arguments, DiffLimit, cancellationToken).ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        var text = Text(output.Value.Output);
        var truncated = output.Value.OutputTruncated;
        var lines = text.Split('\n');
        if (lines.Length > DiffLines)
        {
            text = string.Join('\n', lines.Take(DiffLines));
            truncated = true;
        }

        return new GitDiffDto(text, truncated);
    }

    public Task<Result<Unit>> StageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        OnPathsAsync(location, ["add", "-A"], paths, cancellationToken);

    // By the standard input: a long list of paths does not fit in a command line.
    private async Task<Result<Unit>> OnPathsAsync(
        GitLocation location, IReadOnlyList<string> command, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (paths.Count == 0)
        {
            return Result.Success();
        }

        using var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\0', paths)));
        return await DoAsync(location, [.. command, "--pathspec-from-file=-", "--pathspec-file-nul"], cancellationToken, input)
            .ConfigureAwait(false);
    }

    public async Task<Result<Unit>> UnstageAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var head = await RunAsync(location, ["rev-parse", "--verify", "-q", "HEAD"], cancellationToken).ConfigureAwait(false);
        return await OnPathsAsync(
            location, head.IsFailure ? ["rm", "--cached", "-r", "-q"] : ["restore", "--staged"], paths, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<Result<Unit>> DiscardAsync(GitLocation location, IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        OnPathsAsync(location, ["restore", "--worktree"], paths, cancellationToken);

    public async Task<Result<Unit>> CommitAsync(GitLocation location, string message, CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(message));
        var hooks = await GlobalHooksAsync(location, cancellationToken).ConfigureAwait(false);
        return await DoAsync(
            location, hooks is null ? ["commit", "--no-verify", "--cleanup=strip", "-F", "-"] : ["commit", "--cleanup=strip", "-F", "-"],
            cancellationToken, input, hooks: hooks).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<GitCommitDto>>> LogAsync(GitLocation location, string? path, int skip, CancellationToken cancellationToken)
    {
        var head = await RunAsync(location, ["rev-parse", "--verify", "-q", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (head.IsFailure)
        {
            return head.Error!.Code == "git.failed" ? Array.Empty<GitCommitDto>() : head.Error;
        }

        List<string> arguments =
        [
            "log", "-z", "--no-show-signature", "--format=%H%x1f%an%x1f%aI%x1f%s", "--max-count=100",
            "--skip=" + skip.ToString(CultureInfo.InvariantCulture), "--",
        ];
        if (path is not null)
        {
            arguments.Add(path);
        }

        var output = await RunAsync(location, arguments, cancellationToken).ConfigureAwait(false);
        return output.IsFailure ? output.Error! : Result<IReadOnlyList<GitCommitDto>>.Success(GitParsers.Log(Text(output.Value)));
    }

    public async Task<Result<IReadOnlyList<GitCommitFileDto>>> GetCommitFilesAsync(GitLocation location, string commit, CancellationToken cancellationToken)
    {
        if (!ObjectName().IsMatch(commit))
        {
            return Fail("git.name_invalid", "The name is not valid.", ErrorCategory.Validation);
        }

        var output = await RunAsync(
            location, ["diff-tree", "-r", "-z", "-M", "--name-status", "--no-commit-id", "--root", "--diff-merges=first-parent", commit, "--"],
            cancellationToken).ConfigureAwait(false);
        return output.IsFailure ? output.Error! : Result<IReadOnlyList<GitCommitFileDto>>.Success(GitParsers.NameStatus(Text(output.Value)));
    }

    public async Task<Result<byte[]>> ReadFileAsync(GitLocation location, string commit, string path, CancellationToken cancellationToken)
    {
        if (!ObjectName().IsMatch(commit))
        {
            return Fail("git.name_invalid", "The name is not valid.", ErrorCategory.Validation);
        }

        var output = await RawAsync(location, ["cat-file", "blob", $"{commit}:{path}"], TextLimit, cancellationToken).ConfigureAwait(false);
        return output.IsFailure ? output.Error!
            : output.Value.OutputTruncated ? Fail("git.too_large", "The file is too large.", ErrorCategory.Validation)
            : output.Value.Output;
    }

    public Task<Result<GitOutgoingDto>> GetStagedAsync(GitLocation location, Action<GitAddedLine> added, CancellationToken cancellationToken) =>
        AddedAsync(location, added, ["diff", "--cached", "--full-index", "-U0", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames", "--ignore-submodules=all", "--"], cancellationToken);

    public async Task<Result<GitOutgoingDto>> GetUnpushedAsync(
        GitLocation location, string remote, Action<GitAddedLine> added, CancellationToken cancellationToken)
    {
        if (!IsRemoteName(remote))
        {
            return Fail("git.name_invalid", "The name is not valid.", ErrorCategory.Validation);
        }

        var push = await AddressesAsync(location, remote, push: true, cancellationToken).ConfigureAwait(false);
        var fetch = await AddressesAsync(location, remote, push: false, cancellationToken).ConfigureAwait(false);
        if (push.IsFailure || fetch.IsFailure)
        {
            return push.Error ?? fetch.Error!;
        }

        List<string> arguments =
        [
            "log", "-p", "--full-index", "-U0", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames", "--no-show-signature",
            // The message goes too, one space before each line, so that no line of it reads as the start of a file.
            "--ignore-submodules=all", "--diff-merges=first-parent", "--format=commit:%H%n%w(0,1,1)%B", "HEAD",
        ];

        // What the remote already has is known only when the push goes to the address that is fetched from.
        if (push.Value.Count == 1 && fetch.Value.Count > 0 && push.Value[0] == fetch.Value[0])
        {
            arguments.AddRange(["--not", "--remotes=" + remote]);
        }

        arguments.Add("--");
        return await AddedAsync(location, added, arguments, cancellationToken).ConfigureAwait(false);
    }

    // Git resolves it, so what is shown is what it will use: pushurl, several url entries and rewrites included.
    public async Task<Result<string>> GetPushAddressAsync(GitLocation location, string remote, CancellationToken cancellationToken)
    {
        if (!IsRemoteName(remote))
        {
            return Fail("git.name_invalid", "The name is not valid.", ErrorCategory.Validation);
        }

        var addresses = await AddressesAsync(location, remote, push: true, cancellationToken).ConfigureAwait(false);
        if (addresses.IsFailure)
        {
            return addresses.Error!;
        }

        return addresses.Value is [var only] && (GitUrls.IsAcceptedDestination(only) || (AllowLocalRemotes && Path.IsPathFullyQualified(only)))
            ? only
            : Fail("git.push_destination_refused", "A push needs exactly one https or SSH address without password.", ErrorCategory.Validation);
    }

    private async Task<Result<IReadOnlyList<string>>> AddressesAsync(
        GitLocation location, string remote, bool push, CancellationToken cancellationToken)
    {
        List<string> arguments = push ? ["remote", "get-url", "--push", "--all", "--", remote] : ["remote", "get-url", "--all", "--", remote];
        var output = await RunAsync(location, arguments, cancellationToken).ConfigureAwait(false);
        return output.IsFailure
            ? output.Error!
            : Result<IReadOnlyList<string>>.Success(Text(output.Value).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToArray());
    }

    private async Task<Result<GitOutgoingDto>> AddedAsync(
        GitLocation location, Action<GitAddedLine> added, List<string> arguments, CancellationToken cancellationToken)
    {
        using var reader = new GitDiffReader(added);
        var output = await RawAsync(location, arguments, 0, cancellationToken, part: bytes => reader.Read(bytes.Span)).ConfigureAwait(false);
        return output.IsFailure ? output.Error! : reader.Finish();
    }

    public async Task<Result<string>> ResolveCommitAsync(GitLocation location, string revision, CancellationToken cancellationToken)
    {
        var output = await RunAsync(location, ["rev-parse", "--verify", "-q", "--end-of-options", revision + "^{commit}"], cancellationToken)
            .ConfigureAwait(false);
        return output.IsFailure ? output.Error! : Text(output.Value).Trim().Split('\n')[^1];
    }

    public async Task<Result<IReadOnlyList<GitBranchDto>>> GetBranchesAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var output = await RunAsync(
            location, ["for-each-ref", "--format=%(refname)%00%(upstream:short)%00%(HEAD)", "refs/heads", "refs/remotes"], cancellationToken)
            .ConfigureAwait(false);
        if (output.IsFailure)
        {
            return output.Error!;
        }

        return Text(output.Value).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r').Split('\0'))
            .Where(f => f.Length == 3 && !f[0].EndsWith("/HEAD", StringComparison.Ordinal))
            .Select(f =>
            {
                var remote = f[0].StartsWith("refs/remotes/", StringComparison.Ordinal);
                return new GitBranchDto(f[0][(remote ? 13 : 11)..], remote, f[2] == "*", f[1].Length > 0 ? f[1] : null);
            })
            .ToArray();
    }

    public async Task<Result<Unit>> SwitchAsync(GitLocation location, string branch, bool create, string? follow, CancellationToken cancellationToken)
    {
        var valid = await CheckBranchAsync(location, branch, cancellationToken).ConfigureAwait(false);
        if (valid.IsFailure)
        {
            return valid;
        }

        if (follow is not null)
        {
            var target = await CheckBranchAsync(location, follow, cancellationToken).ConfigureAwait(false);
            return target.IsFailure ? target : await DoAsync(location, ["switch", "--quiet", "-c", branch, "--track", follow], cancellationToken).ConfigureAwait(false);
        }

        return await DoAsync(location, create ? ["switch", "--quiet", "-c", branch] : ["switch", "--quiet", "--no-guess", branch], cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<Unit>> DeleteBranchAsync(GitLocation location, string branch, CancellationToken cancellationToken)
    {
        var valid = await CheckBranchAsync(location, branch, cancellationToken).ConfigureAwait(false);
        return valid.IsFailure ? valid : await DoAsync(location, ["branch", "-d", "--", branch], cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<Unit>> CheckBranchAsync(GitLocation location, string branch, CancellationToken cancellationToken)
    {
        if (branch.StartsWith('-') || branch.Contains('@', StringComparison.Ordinal))
        {
            return Result.Failure(Error.Validation("git.name_invalid", "The name is not valid."));
        }

        var checkedName = await RunAsync(location, ["check-ref-format", "--branch", branch], cancellationToken).ConfigureAwait(false);
        return checkedName.IsSuccess ? Result.Success()
            : checkedName.Error!.Code == "git.blocked_configuration" ? Result.Failure(checkedName.Error)
            : Result.Failure(Error.Validation("git.name_invalid", "The name is not valid."));
    }

    private static bool IsRemoteName(string name) =>
        name.Length is > 0 and <= 100 && name[0] != '-' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private bool IsAccepted(string url) => GitUrls.IsAccepted(url) || (AllowLocalRemotes && Path.IsPathFullyQualified(url));

    public async Task<Result<Unit>> AddRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken)
    {
        if (!IsRemoteName(name) || !IsAccepted(url))
        {
            return Result.Failure(Error.Validation("git.address_refused", "Use an https or SSH address without password."));
        }

        return await DoAsync(location, ["remote", "add", "--", name, url], cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<Unit>> ReplaceRemoteAsync(GitLocation location, string name, string url, CancellationToken cancellationToken)
    {
        // The new address is checked first: a refused one must not leave the project without any.
        if (!IsRemoteName(name) || !IsAccepted(url))
        {
            return Result.Failure(Error.Validation("git.address_refused", "Use an https or SSH address without password."));
        }

        // Removing and adding, not "set-url": it also drops the tracking branches and any other push address.
        var removed = await DoAsync(location, ["remote", "remove", "--", name], cancellationToken).ConfigureAwait(false);
        return removed.IsFailure
            ? removed
            : await DoAsync(location, ["remote", "add", "--", name, url], cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> FetchAsync(GitLocation location, string remote, Action<string>? progress, CancellationToken cancellationToken) =>
        IsRemoteName(remote)
            ? DoAsync(location, ["fetch", "--prune", "--no-recurse-submodules", "--progress", remote], cancellationToken, progress: progress)
            : Task.FromResult(Result.Failure(Error.Validation("git.name_invalid", "The name is not valid.")));

    public async Task<Result<Unit>> MergeAsync(GitLocation location, string branch, bool onlyForward, CancellationToken cancellationToken)
    {
        var valid = await CheckBranchAsync(location, branch, cancellationToken).ConfigureAwait(false);
        return valid.IsFailure
            ? valid
            : await DoAsync(
                location, ["merge", onlyForward ? "--ff-only" : "--no-ff", "--no-edit", "--no-verify", branch], cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<Result<Unit>> PushAsync(GitLocation location, string remote, string branch, Action<string>? progress, CancellationToken cancellationToken)
    {
        var valid = await CheckBranchAsync(location, branch, cancellationToken).ConfigureAwait(false);
        if (valid.IsFailure || !IsRemoteName(remote))
        {
            return Result.Failure(Error.Validation("git.name_invalid", "The name is not valid."));
        }

        var destination = await GetPushAddressAsync(location, remote, cancellationToken).ConfigureAwait(false);
        if (destination.IsFailure)
        {
            return Result.Failure(destination.Error!);
        }

        // Git LFS uploads by a hook of the repository, which does not run: pointers would go without their content.
        var attributes = await RunAsync(location, ["grep", "--cached", "-q", "-e", "filter=lfs", "--", ":(glob)**/.gitattributes"], cancellationToken, literalPaths: false)
            .ConfigureAwait(false);
        if (attributes.IsSuccess)
        {
            return Result.Failure(Error.Validation("git.lfs_refused", "Push a repository with Git LFS from the terminal."));
        }

        var hooks = await GlobalHooksAsync(location, cancellationToken).ConfigureAwait(false);
        List<string> arguments = ["push", "--porcelain", "--progress", "--no-recurse-submodules", "--set-upstream"];
        if (hooks is null)
        {
            arguments.Add("--no-verify");
        }

        arguments.Add(remote);
        arguments.Add($"refs/heads/{branch}:refs/heads/{branch}");
        return await DoAsync(location, arguments, cancellationToken, progress: progress, hooks: hooks).ConfigureAwait(false);
    }

    public async Task<Result<Unit>> ResolveAsync(GitLocation location, string path, bool mine, CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(location, cancellationToken).ConfigureAwait(false);
        if (status.IsFailure)
        {
            return status.Error!;
        }

        var change = status.Value.Changes.FirstOrDefault(c => c.Conflict && c.Path == path);
        if (change is null)
        {
            return Result.Failure(Error.Validation("git.no_conflict", "The file has no conflict."));
        }

        if ((mine ? change.Index : change.Work) == 'D')
        {
            return await DoAsync(location, ["rm", "-f", "-q", "--", path], cancellationToken).ConfigureAwait(false);
        }

        var taken = await DoAsync(location, ["checkout", mine ? "--ours" : "--theirs", "--", path], cancellationToken).ConfigureAwait(false);
        return taken.IsFailure ? taken : await StageAsync(location, [path], cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> ConcludeMergeAsync(GitLocation location, CancellationToken cancellationToken) =>
        DoAsync(location, ["commit", "--no-edit", "--no-verify"], cancellationToken);

    public Task<Result<Unit>> AbortMergeAsync(GitLocation location, CancellationToken cancellationToken) =>
        DoAsync(location, ["merge", "--abort"], cancellationToken);

    public async Task<Result<GitCloneDto>> CloneAsync(
        string executable, string url, string folder, Action<string>? progress, CancellationToken cancellationToken)
    {
        if (!IsAccepted(url))
        {
            return Fail("git.address_refused", "Use an https or SSH address without password.", ErrorCategory.Validation);
        }

        var parent = Path.GetDirectoryName(folder);
        if (parent is null || File.Exists(folder) || (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()))
        {
            return Fail("project.name_taken", "The destination must be a new or empty folder.", ErrorCategory.Validation);
        }

        try
        {
            Directory.CreateDirectory(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("project.io_failed", "The folder could not be created.", ErrorCategory.Dependency);
        }

        var temporary = Path.Combine(parent, $".mda-clone-{Guid.NewGuid():N}");
        var clone = new GitCloneDto(temporary, folder, 0, 0, [], [], []);
        var done = false;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var request = Request(
                executable, parent, [],
                ["clone", "--no-checkout", "--no-recurse-submodules", "--template=", "--config", "core.symlinks=false", "--progress", "--", url, temporary],
                write: true) with
            { ErrorLine = progress };
            var running = ExecuteAsync(request, limit.Token);
            while (await Task.WhenAny(running, Task.Delay(1_000, CancellationToken.None)).ConfigureAwait(false) != running)
            {
                // A repository that does not stop growing is stopped.
                if (SizeOf(temporary) > MaxCloneBytes)
                {
                    await limit.CancelAsync().ConfigureAwait(false);
                }
            }

            Result<ProcessOutcome> outcome;
            try
            {
                outcome = await running.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Fail("git.too_large", "The repository is too large.", ErrorCategory.Validation);
            }

            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }

            if (outcome.Value.ExitCode != 0)
            {
                return Failure(outcome.Value).Error!;
            }

            var listed = await ListTreeAsync(executable, clone, cancellationToken).ConfigureAwait(false);
            done = listed.IsSuccess;
            return listed;
        }
        finally
        {
            if (!done)
            {
                Remove(temporary);
            }
        }
    }

    private async Task<Result<GitCloneDto>> ListTreeAsync(string executable, GitCloneDto clone, CancellationToken cancellationToken)
    {
        var location = new GitLocation(executable, clone.TemporaryFolder);
        var head = await RunAsync(location, ["rev-parse", "--verify", "-q", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (head.IsFailure)
        {
            // An empty repository.
            return clone;
        }

        var tree = await RunAsync(location, ["ls-tree", "-r", "-l", "-z", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (tree.IsFailure)
        {
            return tree.Error!;
        }

        var (files, bytes) = (0, 0L);
        var links = new List<string>();
        var submodules = new List<string>();
        var invalid = new List<string>();
        foreach (var entry in Text(tree.Value).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = entry.IndexOf('\t', StringComparison.Ordinal);
            var head4 = entry[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var path = entry[(tab + 1)..];
            if (head4[1] == "commit")
            {
                submodules.Add(path);
                continue;
            }

            files++;
            bytes += long.TryParse(head4[3], CultureInfo.InvariantCulture, out var size) ? size : 0;
            if (head4[0] == "120000")
            {
                links.Add(path);
            }

            if (OperatingSystem.IsWindows() && path.Split('/').Any(p => p.IndexOfAny([':', '*', '?', '"', '<', '>', '|', '\\']) >= 0 || p.EndsWith('.') || p.EndsWith(' ')))
            {
                invalid.Add(path);
            }
        }

        return files > MaxCloneFiles || bytes > MaxCloneBytes
            ? Fail("git.too_large", "The repository is too large.", ErrorCategory.Validation)
            : clone with { Files = files, Bytes = bytes, Links = links, Submodules = submodules, InvalidNames = invalid };
    }

    public async Task<Result<Unit>> FinishCloneAsync(string executable, GitCloneDto clone, CancellationToken cancellationToken)
    {
        if (!IsTemporary(clone.TemporaryFolder))
        {
            return Result.Failure(Error.Validation("git.name_invalid", "The clone is not one of this application."));
        }

        if (clone.Files > 0)
        {
            var written = await DoAsync(new GitLocation(executable, clone.TemporaryFolder), ["reset", "--hard", "--quiet"], cancellationToken)
                .ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written;
            }
        }

        try
        {
            if (Directory.Exists(clone.Folder))
            {
                Directory.Delete(clone.Folder);
            }

            Directory.Move(clone.TemporaryFolder, clone.Folder);
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result.Failure(Error.Validation("project.io_failed", "The folder could not be written."));
        }
    }

    public Task<Result<Unit>> DiscardCloneAsync(GitCloneDto clone, CancellationToken cancellationToken)
    {
        if (IsTemporary(clone.TemporaryFolder))
        {
            Remove(clone.TemporaryFolder);
        }

        return Task.FromResult(Result.Success());
    }

    private static bool IsTemporary(string folder) => Path.GetFileName(folder).StartsWith(".mda-clone-", StringComparison.Ordinal);

    private static long SizeOf(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Sum(f => f.Length)
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // Objects of Git are read-only on Windows; links are removed, never followed.
    private static void Remove(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                file.Attributes = FileAttributes.Normal;
            }

            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What is left is a folder with a name that says it is a clone given up.
        }
    }

    // ---- Running ----

    private ProcessRequest Request(
        string executable, string root, IReadOnlyList<string> extra, IReadOnlyList<string> command, bool write, bool sshBatch = true,
        string? hooks = null, bool literalPaths = true)
    {
        List<string> arguments =
        [
            "-C", root, "--no-pager",
            "-c", "core.fsmonitor=false",
            "-c", "core.hooksPath=" + (hooks ?? "/dev/null"),
            "-c", "safe.bareRepository=explicit",
            "-c", "submodule.recurse=false",
            "-c", "core.protectNTFS=true",
            "-c", "core.protectHFS=true",
            "-c", "maintenance.auto=false",
            "-c", "gc.auto=0",
            "-c", "core.quotepath=false",
            // What is read and sent must not depend on the preferences of the user: paths are parsed, and only the branch goes.
            "-c", "diff.noprefix=false",
            "-c", "diff.mnemonicPrefix=false",
            "-c", "push.followTags=false",
            .. extra,
            .. command,
        ];
        var environment = new Dictionary<string, string>
        {
            ["GIT_TERMINAL_PROMPT"] = "0",
            ["GIT_ALLOW_PROTOCOL"] = AllowLocalRemotes ? "https:ssh:file" : "https:ssh",
            ["GIT_EDITOR"] = ":",
            ["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(Path.GetFullPath(root)) ?? root,
            ["GIT_LFS_SKIP_SMUDGE"] = "1",
            ["LC_ALL"] = "C",
        };
        if (literalPaths)
        {
            environment["GIT_LITERAL_PATHSPECS"] = "1";
        }

        if (!write)
        {
            environment["GIT_OPTIONAL_LOCKS"] = "0";
            environment["GIT_NO_LAZY_FETCH"] = "1";
        }

        if (sshBatch)
        {
            // Without a terminal SSH would wait forever for an answer.
            environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
        }

        return new ProcessRequest
        {
            Executable = executable,
            Arguments = arguments,
            Environment = environment,
            RemoveVariable = name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase),
            OutputLimit = TextLimit,
        };
    }

    // Git enters a folder of the index that holds a .git and obeys its configuration (ADR-MDA-087). Hidden folders are looked
    // into; on Windows a linked folder is followed by Git, so it counts as a repository inside.
    private static Result<IReadOnlyList<string>> NestedRepositories(string root)
    {
        try
        {
            return Result<IReadOnlyList<string>>.Success(FindNested(root));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder is gone or cannot be read: without looking, Git does not run.
            return Fail("project.io_failed", "The folder of the project could not be read.", ErrorCategory.Dependency);
        }
    }

    private static Result<IReadOnlyList<string>> StorageProblems(string root)
    {
        try
        {
            return Result<IReadOnlyList<string>>.Success(GitStorageGuard.Blocked(root));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Fail("project.io_failed", "The folder of the project could not be read.", ErrorCategory.Dependency);
        }
    }

    private static List<string> FindNested(string root)
    {
        var found = new List<string>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
        while (pending.Count > 0 && found.Count < 20)
        {
            var folder = pending.Pop();
            var top = folder.Parent is null || Path.GetRelativePath(root, folder.FullName) == ".";
            foreach (var entry in folder.EnumerateFileSystemInfos("*", options))
            {
                var name = Path.GetRelativePath(root, entry.FullName).Replace('\\', '/');
                if (entry.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                {
                    if (!top)
                    {
                        found.Add(name);
                    }
                }
                else if (entry is DirectoryInfo child)
                {
                    if (child.LinkTarget is null)
                    {
                        pending.Push(child);
                    }
                    else if (OperatingSystem.IsWindows())
                    {
                        found.Add(name);
                    }
                }
            }
        }

        return found;
    }

    private async Task<Result<IReadOnlyList<GitConfigEntry>>> ReadConfigurationAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var storage = StorageProblems(location.Root);
        if (storage.IsFailure || storage.Value.Count > 0)
        {
            return storage.Error ?? Fail("git.blocked_configuration", "The configuration of the repository is not allowed.", ErrorCategory.Validation);
        }

        var outcome = await ExecuteAsync(
            Request(location.Executable, location.Root, [], ["config", "--list", "--show-scope", "--includes", "-z"], write: false),
            cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error!;
        }

        if (outcome.Value.ExitCode != 0)
        {
            return Failure(outcome.Value).Error!;
        }

        // A configuration cut short cannot be judged.
        return outcome.Value.OutputTruncated
            ? Fail("git.blocked_configuration", "The configuration is too large.", ErrorCategory.Validation)
            : Result<IReadOnlyList<GitConfigEntry>>.Success(GitConfigGuard.Parse(Text(outcome.Value.Output)));
    }

    // Only the hooks folder the user chose in their own configuration, outside the project, may run.
    private async Task<string?> GlobalHooksAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var config = await ReadConfigurationAsync(location, cancellationToken).ConfigureAwait(false);
        var value = config.IsSuccess
            ? config.Value.LastOrDefault(e => e.Scope is "global" or "system" && e.Key.Equals("core.hookspath", StringComparison.OrdinalIgnoreCase))?.Value
            : null;
        if (value is null || !Path.IsPathFullyQualified(value))
        {
            return null;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location.Root)) + Path.DirectorySeparatorChar;
        return (Path.GetFullPath(value) + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase) ? null : value;
    }

    private async Task<Result<ProcessOutcome>> RawAsync(
        GitLocation location, IReadOnlyList<string> command, int limit, CancellationToken cancellationToken,
        bool write = false, Stream? input = null, Action<string>? progress = null, string? hooks = null, bool literalPaths = true,
        Action<ReadOnlyMemory<byte>>? part = null)
    {
        var nested = NestedRepositories(location.Root);
        if (nested.IsFailure)
        {
            return nested.Error!;
        }

        if (nested.Value.Count > 0)
        {
            return Fail("git.blocked_configuration", "There is a repository inside the project.", ErrorCategory.Validation);
        }

        var config = await ReadConfigurationAsync(location, cancellationToken).ConfigureAwait(false);
        if (config.IsFailure)
        {
            return config.Error!;
        }

        var blocked = GitConfigGuard.Blocked(config.Value);
        if (blocked.Count > 0 && GitConfigGuard.Hash(blocked) is var hash && (hash is null || hash != location.TrustedHash))
        {
            return Fail("git.blocked_configuration", "The configuration of the repository is not allowed.", ErrorCategory.Validation);
        }

        var ownSsh = config.Value.Any(e => e.Key.Equals("core.sshcommand", StringComparison.OrdinalIgnoreCase));
        var request = Request(location.Executable, location.Root, [], command, write, !ownSsh, hooks, literalPaths) with
        {
            OutputLimit = limit,
            Input = input,
            OutputPart = part,
            ErrorLine = progress is null ? null : line => progress(GitUrls.Mask(line)),
        };
        var outcome = await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        return outcome.IsFailure ? outcome : outcome.Value.ExitCode == 0 ? outcome : Failure(outcome.Value).Error!;
    }

    private async Task<Result<byte[]>> RunAsync(
        GitLocation location, IReadOnlyList<string> command, CancellationToken cancellationToken, bool literalPaths = true)
    {
        var outcome = await RawAsync(location, command, TextLimit, cancellationToken, literalPaths: literalPaths).ConfigureAwait(false);
        return outcome.IsFailure ? outcome.Error! : outcome.Value.Output;
    }

    private async Task<Result<Unit>> DoAsync(
        GitLocation location, IReadOnlyList<string> command, CancellationToken cancellationToken,
        Stream? input = null, Action<string>? progress = null, string? hooks = null)
    {
        var outcome = await RawAsync(location, command, TextLimit, cancellationToken, write: true, input, progress, hooks).ConfigureAwait(false);
        return outcome.IsFailure ? Result.Failure(outcome.Error!) : Result.Success();
    }

    private static async Task<Result<ProcessOutcome>> ExecuteAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await BoundedProcess.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Win32Exception)
        {
            return Fail("git.not_found", "Git could not be started.", ErrorCategory.Dependency);
        }
    }

    // LC_ALL=C keeps these messages in English.
    private static Result<Unit> Failure(ProcessOutcome outcome)
    {
        var text = outcome.ErrorTail + "\n" + Encoding.UTF8.GetString(outcome.Output.AsSpan(0, Math.Min(outcome.Output.Length, 4_000)));
        bool Has(string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
        var code = Has("dubious ownership") ? "git.owned_by_other"
            : Has("Authentication failed") || Has("could not read Username") || Has("Permission denied (publickey") ? "git.auth_failed"
            : Has("Host key verification failed") ? "git.host_unknown"
            : Has("[rejected]") || Has("non-fast-forward") || Has("fetch first") ? "git.push_rejected"
            : Has("index.lock") ? "git.locked"
            : Has("Automatic merge failed") || Has("CONFLICT") ? "git.conflicts"
            : Has("Not possible to fast-forward") || Has("Diverging branches") ? "git.not_fast_forward"
            : Has("not fully merged") ? "git.not_merged"
            : Has("would be overwritten") ? "git.would_overwrite"
            : Has("Please tell me who you are") || Has("empty ident") ? "git.no_identity"
            : Has("nothing to commit") || Has("no changes added") ? "git.nothing_to_commit"
            : "git.failed";
        return Result.Failure(new Error(code, GitUrls.Mask(outcome.ErrorTail.Trim()), ErrorCategory.Dependency));
    }

    private static Error Fail(string code, string message, ErrorCategory category) => new(code, message, category);

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}

/// <summary>Registers the Git client.</summary>
public static class GitServiceCollectionExtensions
{
    /// <summary>Adds the installed Git as the Git client.</summary>
    public static IServiceCollection AddMdaGit(this IServiceCollection services) => services.AddSingleton<IGitClient>(_ => new GitClient());
}
