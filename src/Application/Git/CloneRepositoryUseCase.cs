using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Clones into a temporary folder and writes the files only after the user saw what came (ADR-MDA-087).</summary>
internal sealed class CloneRepositoryUseCase(
    IGitClient git,
    IProjectRepository projects,
    IPreferenceRepository preferences,
    IProjectFileStore files,
    IProjectUseCases projectUseCases,
    IConfirmationTokens tokens) : ICloneRepositoryUseCase
{
    private readonly GitProject _project = new(git, projects, preferences);

    public async Task<Result<GitClonePreview>> DownloadAsync(
        string address, string folder, Action<string>? progress, CancellationToken cancellationToken)
    {
        var root = files.ValidateRoot(folder);
        if (root.IsFailure)
        {
            return root.Error!;
        }

        var installation = await _project.InstallationAsync(cancellationToken).ConfigureAwait(false);
        if (installation.IsFailure)
        {
            return installation.Error!;
        }

        var clone = await git.CloneAsync(installation.Value.Executable, address.Trim(), root.Value, progress, cancellationToken)
            .ConfigureAwait(false);
        return clone.IsFailure
            ? clone.Error!
            : new GitClonePreview(clone.Value, tokens.Issue(Guid.Empty, HashOf(clone.Value)).Token);
    }

    public async Task<Result<ProjectDto>> FinishAsync(GitClonePreview preview, CancellationToken cancellationToken)
    {
        if (!tokens.TryConsume(preview.Token, Guid.Empty, HashOf(preview.Downloaded)))
        {
            await git.DiscardCloneAsync(preview.Downloaded, cancellationToken).ConfigureAwait(false);
            return Error.Conflict("git.confirmation_expired", "Clone again.");
        }

        var installation = await _project.InstallationAsync(cancellationToken).ConfigureAwait(false);
        if (installation.IsFailure)
        {
            return installation.Error!;
        }

        var finished = await git.FinishCloneAsync(installation.Value.Executable, preview.Downloaded, cancellationToken).ConfigureAwait(false);
        if (finished.IsFailure)
        {
            await git.DiscardCloneAsync(preview.Downloaded, cancellationToken).ConfigureAwait(false);
            return finished.Error!;
        }

        return await projectUseCases.OpenFolderAsync(preview.Downloaded.Folder, createManifest: true, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> DiscardAsync(GitClonePreview preview, CancellationToken cancellationToken) =>
        git.DiscardCloneAsync(preview.Downloaded, cancellationToken);

    private static string HashOf(GitCloneDto clone) => GitProject.HashOf([clone.TemporaryFolder, clone.Folder]);
}
