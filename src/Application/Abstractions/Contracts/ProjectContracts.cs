using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Contracts.Projects;

/// <summary>A project known on this machine (ADR-MDA-085). The id is local: two clones of one origin are two projects.</summary>
public sealed record ProjectDto(Guid Id, string Name, string RootPath, DateTimeOffset OpenedAtUtc);

/// <summary>A connection as the project file names it: never a server, user or database.</summary>
public sealed record ProjectConnectionAlias(string Alias, string ConnectorId);

/// <summary>A script tied to a connection alias.</summary>
public sealed record ProjectScript(string Path, string Connection);

/// <summary>What <c>mda-project.json</c> holds; everything in it may be published.</summary>
public sealed record ProjectManifest(string Name, IReadOnlyList<ProjectConnectionAlias> Connections, IReadOnlyList<ProjectScript> Scripts)
{
    /// <summary>The version of the file format written by this application.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The version of the file that was read.</summary>
    public int FormatVersion { get; init; } = CurrentVersion;

    /// <summary>A project with nothing in it yet.</summary>
    public static ProjectManifest Empty(string name) => new(name, [], []);
}

/// <summary>A file or folder of a project, relative to its root, always with <c>/</c>.</summary>
public sealed record ProjectEntry(string Path, bool IsFolder, bool IsLink, long Size);

/// <summary>The files of a project; <see cref="Truncated"/> says some were left out by the limits.</summary>
public sealed record ProjectTree(IReadOnlyList<ProjectEntry> Entries, bool Truncated);

/// <summary>A project opened for display.</summary>
/// <param name="Project">The local record.</param>
/// <param name="Manifest">The project file; an empty one when it could not be read.</param>
/// <param name="ManifestError">Why the project file could not be read, or null.</param>
/// <param name="Links">Which local connection each alias stands for.</param>
public sealed record ProjectDetailsDto(
    ProjectDto Project, ProjectManifest Manifest, string? ManifestError, IReadOnlyDictionary<string, ConnectionId> Links)
{
    /// <summary>Whether the project file must not be rewritten: it is invalid or from a newer version.</summary>
    public bool ReadOnly => ManifestError is not null || Manifest.FormatVersion > ProjectManifest.CurrentVersion;
}

/// <summary>A database object the user marked, to open it from a list (ADR-MDA-085, RF-MDA-017). It belongs to a connection; an empty <c>Database</c> means the one of the profile.</summary>
public sealed record FavoriteDto(
    Guid Id, ConnectionId ConnectionId, string Database, string ObjectId, string Kind, string DisplayName, string Label, string Folder);

/// <summary>A marked line of a script of a project (RF-MDA-027). The text of the line is not stored, only its hash.</summary>
public sealed record BookmarkDto(Guid Id, Guid ProjectId, string Path, int Line, string LineHash, string Label);
