using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Abstractions.UseCases;

/// <summary>Projects: folders of scripts tied to local connections (ADR-MDA-085, RF-MDA-008 and 061).</summary>
public interface IProjectUseCases
{
    /// <summary>Where new projects go by default.</summary>
    string DefaultFolder { get; }

    /// <summary>The projects of this machine, the last opened first.</summary>
    Task<Result<IReadOnlyList<ProjectDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Creates a project in <paramref name="folder"/>.</summary>
    Task<Result<ProjectDto>> CreateAsync(string name, string folder, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a folder as a project. Without a project file it fails with <c>project.manifest_missing</c>, unless
    /// <paramref name="createManifest"/> says to write one; nothing else in the folder changes.
    /// </summary>
    Task<Result<ProjectDto>> OpenFolderAsync(string folder, bool createManifest, CancellationToken cancellationToken);

    /// <summary>Reads a project and marks it as the last opened.</summary>
    Task<Result<ProjectDetailsDto>> LoadAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Forgets a project; the folder stays.</summary>
    Task<Result<Unit>> ForgetAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>The project that was open the last time, or null.</summary>
    Task<Result<Guid?>> GetActiveAsync(CancellationToken cancellationToken);

    /// <summary>Remembers the open project.</summary>
    Task<Result<Unit>> SetActiveAsync(Guid? projectId, CancellationToken cancellationToken);

    /// <summary>Whether the left panel was left on the "Projeto" tab.</summary>
    Task<Result<bool>> GetPanelShownAsync(CancellationToken cancellationToken);

    /// <summary>Remembers the tab of the left panel.</summary>
    Task<Result<Unit>> SetPanelShownAsync(bool shown, CancellationToken cancellationToken);

    /// <summary>Adds a connection to the project under an alias that says only the kind of database, and returns the alias.</summary>
    Task<Result<string>> AddConnectionAsync(Guid projectId, ConnectionId connectionId, CancellationToken cancellationToken);

    /// <summary>Says which local connection an alias stands for.</summary>
    Task<Result<Unit>> LinkAsync(Guid projectId, string alias, ConnectionId connectionId, CancellationToken cancellationToken);

    /// <summary>Renames an alias; the new name is written to the project file.</summary>
    Task<Result<Unit>> RenameAliasAsync(Guid projectId, string alias, string newAlias, CancellationToken cancellationToken);

    /// <summary>Removes an alias and the ties of the scripts to it.</summary>
    Task<Result<Unit>> RemoveConnectionAsync(Guid projectId, string alias, CancellationToken cancellationToken);

    /// <summary>Ties a script to an alias, or with null removes the tie.</summary>
    Task<Result<Unit>> SetScriptConnectionAsync(Guid projectId, string path, string? alias, CancellationToken cancellationToken);
}

/// <summary>Files of a project; the screen sends the project id and relative paths, never a folder.</summary>
public interface IProjectFileUseCases
{
    /// <summary>Lists files and folders.</summary>
    Task<Result<ProjectTree>> ListAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>The full path of a file, checked to be inside the project and not behind a link.</summary>
    Task<Result<string>> ResolveAsync(Guid projectId, string path, CancellationToken cancellationToken);

    /// <summary>Creates an empty file.</summary>
    Task<Result<Unit>> CreateFileAsync(Guid projectId, string path, CancellationToken cancellationToken);

    /// <summary>Creates a folder.</summary>
    Task<Result<Unit>> CreateFolderAsync(Guid projectId, string path, CancellationToken cancellationToken);

    /// <summary>Renames a file or folder, keeping connection ties and bookmarks.</summary>
    Task<Result<Unit>> RenameAsync(Guid projectId, string from, string to, CancellationToken cancellationToken);

    /// <summary>Copies a file beside itself and returns the new path.</summary>
    Task<Result<string>> DuplicateAsync(Guid projectId, string path, CancellationToken cancellationToken);

    /// <summary>Deletes a file or folder from the disk, with its connection ties and bookmarks.</summary>
    Task<Result<Unit>> DeleteAsync(Guid projectId, string path, CancellationToken cancellationToken);
}
