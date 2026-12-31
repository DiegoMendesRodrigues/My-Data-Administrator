using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Fetch, pull and push; a push always asks and never forces (ADR-MDA-087).</summary>
internal sealed class GitSyncUseCase(
    IGitClient git,
    IProjectRepository projects,
    IPreferenceRepository preferences,
    ISqlCredentialDetector credentials,
    IConfirmationTokens tokens) : IGitSyncUseCase
{
    private readonly GitProject _project = new(git, projects, preferences);

    public Task<Result<Unit>> FetchAsync(Guid projectId, Action<string>? progress, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                var target = await TargetAsync(location, cancellationToken).ConfigureAwait(false);
                return target.IsFailure
                    ? target.Error!
                    : await git.FetchAsync(location, target.Value.Remote.Name, progress, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    public Task<Result<Unit>> PullAsync(Guid projectId, Action<string>? progress, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                var target = await TargetAsync(location, cancellationToken).ConfigureAwait(false);
                if (target.IsFailure)
                {
                    return target.Error!;
                }

                var fetched = await git.FetchAsync(location, target.Value.Remote.Name, progress, cancellationToken).ConfigureAwait(false);
                if (fetched.IsFailure)
                {
                    return fetched;
                }

                var status = await git.GetStatusAsync(location, cancellationToken).ConfigureAwait(false);
                if (status.IsFailure)
                {
                    return status.Error!;
                }

                return status.Value is { Upstream: { } upstream, Behind: > 0 }
                    ? await git.MergeAsync(location, upstream, status.Value.Ahead == 0, cancellationToken).ConfigureAwait(false)
                    : Result.Success();
            },
            cancellationToken);

    public Task<Result<GitPushPreview>> PreparePushAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync<GitPushPreview>(
            projectId,
            async location =>
            {
                var read = await ReadAsync(location, cancellationToken).ConfigureAwait(false);
                if (read.IsFailure)
                {
                    return read.Error!;
                }

                var (target, outgoing, findings, hash) = read.Value;
                return new GitPushPreview(
                    target.Remote.Name, target.Remote.Url, target.Branch, outgoing.Commits, findings,
                    tokens.Issue(projectId, hash).Token);
            },
            cancellationToken);

    public Task<Result<Unit>> PushAsync(Guid projectId, string token, Action<string>? progress, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                var read = await ReadAsync(location, cancellationToken).ConfigureAwait(false);
                if (read.IsFailure)
                {
                    return read.Error!;
                }

                var (target, _, _, hash) = read.Value;
                return tokens.TryConsume(token, projectId, hash)
                    ? await git.PushAsync(location, target.Remote.Name, target.Branch, progress, cancellationToken).ConfigureAwait(false)
                    : Result.Failure(GitProject.ConfirmationRequired());
            },
            cancellationToken);

    private async Task<Result<(Target Target, GitOutgoingDto Outgoing, IReadOnlyList<PublicationFinding> Findings, string Hash)>> ReadAsync(
        GitLocation location, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(location, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure)
        {
            return target.Error!;
        }

        // What is shown and confirmed is where the push goes, not the address the remote is fetched from.
        var address = await git.GetPushAddressAsync(location, target.Value.Remote.Name, cancellationToken).ConfigureAwait(false);
        if (address.IsFailure)
        {
            return address.Error!;
        }

        var destination = new Target(target.Value.Remote with { Url = address.Value }, target.Value.Branch);
        var head = await git.ResolveCommitAsync(location, "HEAD", cancellationToken).ConfigureAwait(false);
        if (head.IsFailure)
        {
            return head.Error!;
        }

        var scanner = new PublicationScanner(credentials);
        var outgoing = await git.GetUnpushedAsync(location, target.Value.Remote.Name, scanner.Add, cancellationToken).ConfigureAwait(false);
        if (outgoing.IsFailure)
        {
            return outgoing.Error!;
        }

        var findings = scanner.Finish(outgoing.Value);
        var hash = GitProject.HashOf(
            [destination.Remote.Name, destination.Remote.Url, destination.Branch, head.Value], GitProject.Lines(outgoing.Value, findings));
        return (destination, outgoing.Value, findings, hash);
    }

    // The remote the branch follows, or origin, or the only one there is.
    private async Task<Result<Target>> TargetAsync(GitLocation location, CancellationToken cancellationToken)
    {
        var status = await git.GetStatusAsync(location, cancellationToken).ConfigureAwait(false);
        if (status.IsFailure)
        {
            return status.Error!;
        }

        if (status.Value.Detached || !status.Value.HasCommits)
        {
            return Error.Validation("git.no_branch", "There is no branch with commits.");
        }

        var remotes = status.Value.Remotes;
        var remote = remotes.FirstOrDefault(r => status.Value.Upstream?.StartsWith(r.Name + "/", StringComparison.Ordinal) == true)
            ?? remotes.FirstOrDefault(r => r.Name == "origin")
            ?? (remotes.Count == 1 ? remotes[0] : null);
        return remote is null
            ? Error.Validation("git.no_remote", "Add a remote first.")
            : new Target(remote, status.Value.Branch);
    }

    private sealed record Target(GitRemote Remote, string Branch);
}
