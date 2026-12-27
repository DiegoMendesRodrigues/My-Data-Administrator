using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Projects;

/// <summary>
/// The only way to the files of a project (ADR-MDA-087). Every path is relative to the root and stays inside it; links and
/// junctions are never followed, and nothing named <c>.git</c> is reached.
/// </summary>
public interface IProjectFileStore
{
    /// <summary>Where new projects go by default.</summary>
    string DefaultFolder { get; }

    /// <summary>The full form of a folder that may hold a project; refuses drive roots, the home folder and the data folder.</summary>
    Result<string> ValidateRoot(string folder);

    /// <summary>The full path of a file of the project.</summary>
    Result<string> Resolve(string root, string relativePath);

    /// <summary>Lists files and folders.</summary>
    Task<Result<ProjectTree>> ListAsync(string root, CancellationToken cancellationToken);

    /// <summary>Reads <c>mda-project.json</c>; fails with <c>project.manifest_missing</c> when there is none.</summary>
    Task<Result<ProjectManifest>> ReadManifestAsync(string root, CancellationToken cancellationToken);

    /// <summary>Writes <c>mda-project.json</c>, always the same way for the same content.</summary>
    Task<Result<Unit>> WriteManifestAsync(string root, ProjectManifest manifest, CancellationToken cancellationToken);

    /// <summary>Creates the root, the standard folders and the Git files, leaving what already exists.</summary>
    Task<Result<Unit>> CreateScaffoldAsync(string root, CancellationToken cancellationToken);

    /// <summary>Creates an empty file; never over an existing one.</summary>
    Task<Result<Unit>> CreateFileAsync(string root, string relativePath, CancellationToken cancellationToken);

    /// <summary>Writes a file of the project, creating its folders.</summary>
    Task<Result<Unit>> WriteFileAsync(string root, string relativePath, byte[] content, CancellationToken cancellationToken);

    /// <summary>Creates a folder.</summary>
    Task<Result<Unit>> CreateFolderAsync(string root, string relativePath, CancellationToken cancellationToken);

    /// <summary>Renames or moves a file or folder inside the project; never over an existing one.</summary>
    Task<Result<Unit>> RenameAsync(string root, string from, string to, CancellationToken cancellationToken);

    /// <summary>Copies a file beside itself and returns the new relative path.</summary>
    Task<Result<string>> DuplicateAsync(string root, string relativePath, CancellationToken cancellationToken);

    /// <summary>Deletes a file, or a folder with what is inside it; a link is removed without touching its target.</summary>
    Task<Result<Unit>> DeleteAsync(string root, string relativePath, CancellationToken cancellationToken);
}
