using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Commits exactly what was checked and shown (ADR-MDA-087).</summary>
internal sealed class GitCommitUseCase(
    IGitClient git,
    IProjectRepository projects,
    IPreferenceRepository preferences,
    ISqlCredentialDetector credentials,
    IConfirmationTokens tokens) : IGitCommitUseCase
{
    private readonly GitProject _project = new(git, projects, preferences);

    public Task<Result<GitCommitPreview>> PrepareAsync(Guid projectId, CancellationToken cancellationToken) =>
        _project.InAsync<GitCommitPreview>(
            projectId,
            async location =>
            {
                var scanner = new PublicationScanner(credentials);
                var staged = await git.GetStagedAsync(location, scanner.Add, cancellationToken).ConfigureAwait(false);
                if (staged.IsFailure)
                {
                    return staged.Error!;
                }

                var findings = scanner.Finish(staged.Value);
                var ticket = tokens.Issue(projectId, GitProject.HashOf(GitProject.Lines(staged.Value, findings)));
                return new GitCommitPreview(findings, ticket.Token);
            },
            cancellationToken);

    public Task<Result<Unit>> CommitAsync(Guid projectId, string message, string token, CancellationToken cancellationToken) =>
        _project.InAsync<Unit>(
            projectId,
            async location =>
            {
                if (string.IsNullOrWhiteSpace(message))
                {
                    return Result.Failure(Error.Validation("git.message_required", "Write what changed."));
                }

                var scanner = new PublicationScanner(credentials);
                var staged = await git.GetStagedAsync(location, scanner.Add, cancellationToken).ConfigureAwait(false);
                if (staged.IsFailure)
                {
                    return staged.Error!;
                }

                var hash = GitProject.HashOf(GitProject.Lines(staged.Value, scanner.Finish(staged.Value)));
                return tokens.TryConsume(token, projectId, hash)
                    ? await git.CommitAsync(location, message, cancellationToken).ConfigureAwait(false)
                    : Result.Failure(GitProject.ConfirmationRequired());
            },
            cancellationToken);
}
