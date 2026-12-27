using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Git;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Contracts.Git;
using MyDataAdministrator.Application.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Git;

/// <summary>Finds Git and the folder of a project for every Git use case.</summary>
internal sealed class GitProject(IGitClient git, IProjectRepository projects, IPreferenceRepository preferences)
{
    internal const string FolderKey = "git.folder";

    public async Task<Result<GitInstallationDto>> InstallationAsync(CancellationToken cancellationToken)
    {
        var folder = await preferences.GetAsync(FolderKey, cancellationToken).ConfigureAwait(false);
        return folder.IsFailure ? folder.Error! : await git.DetectAsync(folder.Value, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GitLocation>> LocationAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var installation = await InstallationAsync(cancellationToken).ConfigureAwait(false);
        if (installation.IsFailure)
        {
            return installation.Error!;
        }

        var project = await ProjectUseCases.FindAsync(projects, projectId, cancellationToken).ConfigureAwait(false);
        if (project.IsFailure)
        {
            return project.Error!;
        }

        var trusted = await projects.GetTrustedConfigurationAsync(projectId, cancellationToken).ConfigureAwait(false);
        return trusted.IsFailure
            ? trusted.Error!
            : new GitLocation(installation.Value.Executable, project.Value.RootPath, trusted.Value);
    }

    /// <summary>Runs an operation in the folder of the project.</summary>
    public async Task<Result<T>> InAsync<T>(Guid projectId, Func<GitLocation, Task<Result<T>>> operation, CancellationToken cancellationToken)
    {
        var location = await LocationAsync(projectId, cancellationToken).ConfigureAwait(false);
        return location.IsFailure ? location.Error! : await operation(location.Value).ConfigureAwait(false);
    }

    public static string HashOf(params IEnumerable<string>[] parts) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u0001', parts.Select(p => string.Join('\0', p))))));

    /// <summary>What the confirmation is tied to: the digest stands for the whole text of the difference.</summary>
    public static IEnumerable<string> Lines(GitOutgoingDto outgoing, IReadOnlyList<PublicationFinding> findings) =>
    [
        outgoing.Digest,
        .. outgoing.Files,
        .. findings.Select(f => f.Risk + ":" + f.Path + ":" + f.Line),
    ];

    public static Error ConfirmationRequired() =>
        Error.Conflict("git.confirmation_required", "What would be published changed: check it again.");
}
