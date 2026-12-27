using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Projects;

/// <summary>Projects (ADR-MDA-085). The folder of a project always comes from the local record, never from the screen.</summary>
internal sealed class ProjectUseCases(
    IProjectRepository projects,
    IProjectFileStore files,
    IConnectionProfileRepository profiles,
    IConnectorRegistry connectors,
    IPreferenceRepository preferences,
    TimeProvider time) : IProjectUseCases
{
    internal const string ActiveKey = "project.active";
    internal const string PanelKey = "navigator.tab";
    internal const int MaxNameLength = 100;

    public string DefaultFolder => files.DefaultFolder;

    public Task<Result<IReadOnlyList<ProjectDto>>> ListAsync(CancellationToken cancellationToken) => projects.ListAsync(cancellationToken);

    public async Task<Result<ProjectDto>> CreateAsync(string name, string folder, CancellationToken cancellationToken)
    {
        if (!IsName(name))
        {
            return Error.Validation("project.name_invalid", "Give the project a name of up to 100 characters.");
        }

        var root = files.ValidateRoot(folder);
        if (root.IsFailure)
        {
            return root.Error!;
        }

        var existing = await files.ReadManifestAsync(root.Value, cancellationToken).ConfigureAwait(false);
        if (existing.IsSuccess || existing.Error!.Code != "project.manifest_missing")
        {
            return Error.Conflict("project.already_exists", "The folder already is a project: open it.");
        }

        var created = await files.CreateScaffoldAsync(root.Value, cancellationToken).ConfigureAwait(false);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var written = await files.WriteManifestAsync(root.Value, ProjectManifest.Empty(name.Trim()), cancellationToken).ConfigureAwait(false);
        return written.IsFailure ? written.Error! : await RegisterAsync(root.Value, name.Trim(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ProjectDto>> OpenFolderAsync(string folder, bool createManifest, CancellationToken cancellationToken)
    {
        var root = files.ValidateRoot(folder);
        if (root.IsFailure)
        {
            return root.Error!;
        }

        var manifest = await files.ReadManifestAsync(root.Value, cancellationToken).ConfigureAwait(false);
        var folderName = Path.GetFileName(root.Value);
        if (manifest.IsSuccess)
        {
            return await RegisterAsync(root.Value, manifest.Value.Name, cancellationToken).ConfigureAwait(false);
        }

        switch (manifest.Error!.Code)
        {
            case "project.manifest_missing" when createManifest:
                var written = await files.WriteManifestAsync(root.Value, ProjectManifest.Empty(folderName), cancellationToken)
                    .ConfigureAwait(false);
                return written.IsFailure ? written.Error! : await RegisterAsync(root.Value, folderName, cancellationToken).ConfigureAwait(false);

            // An invalid or conflicted project file does not hide the folder: the screen says what is wrong.
            case "project.manifest_invalid":
                return await RegisterAsync(root.Value, folderName, cancellationToken).ConfigureAwait(false);

            default:
                return manifest.Error!;
        }
    }

    private async Task<Result<ProjectDto>> RegisterAsync(string root, string name, CancellationToken cancellationToken)
    {
        var list = await projects.ListAsync(cancellationToken).ConfigureAwait(false);
        if (list.IsFailure)
        {
            return list.Error!;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var known = list.Value.FirstOrDefault(p => string.Equals(p.RootPath, root, comparison));
        var project = new ProjectDto(known?.Id ?? Guid.NewGuid(), name, root, time.GetUtcNow());
        var saved = await projects.SaveAsync(project, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : project;
    }

    public async Task<Result<ProjectDetailsDto>> LoadAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var details = read.Value;
        var project = details.Project with
        {
            Name = details.ManifestError is null ? details.Manifest.Name : details.Project.Name,
            OpenedAtUtc = time.GetUtcNow(),
        };
        var saved = await projects.SaveAsync(project, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure ? saved.Error! : details with { Project = project };
    }

    private async Task<Result<ProjectDetailsDto>> ReadAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = await FindAsync(projects, projectId, cancellationToken).ConfigureAwait(false);
        if (project.IsFailure)
        {
            return project.Error!;
        }

        if (!Directory.Exists(project.Value.RootPath))
        {
            return Error.NotFound("project.folder_missing", "The folder of the project no longer exists.");
        }

        var manifest = await files.ReadManifestAsync(project.Value.RootPath, cancellationToken).ConfigureAwait(false);
        if (manifest.IsFailure && manifest.Error!.Category == ErrorCategory.Cancellation)
        {
            return manifest.Error;
        }

        var links = await projects.GetLinksAsync(projectId, cancellationToken).ConfigureAwait(false);
        return links.IsFailure
            ? links.Error!
            : new ProjectDetailsDto(
                project.Value,
                manifest.IsSuccess ? manifest.Value : ProjectManifest.Empty(project.Value.Name),
                manifest.IsSuccess ? null : manifest.Error!.Code,
                links.Value);
    }

    public Task<Result<Unit>> ForgetAsync(Guid projectId, CancellationToken cancellationToken) =>
        projects.RemoveAsync(projectId, cancellationToken);

    public async Task<Result<Guid?>> GetActiveAsync(CancellationToken cancellationToken)
    {
        var value = await preferences.GetAsync(ActiveKey, cancellationToken).ConfigureAwait(false);
        return value.IsFailure ? value.Error! : Guid.TryParse(value.Value, out var id) ? id : (Guid?)null;
    }

    public Task<Result<Unit>> SetActiveAsync(Guid? projectId, CancellationToken cancellationToken) =>
        preferences.SetAsync(ActiveKey, projectId?.ToString("D") ?? string.Empty, cancellationToken);

    public async Task<Result<bool>> GetPanelShownAsync(CancellationToken cancellationToken)
    {
        var value = await preferences.GetAsync(PanelKey, cancellationToken).ConfigureAwait(false);
        return value.IsFailure ? value.Error! : value.Value == "project";
    }

    public Task<Result<Unit>> SetPanelShownAsync(bool shown, CancellationToken cancellationToken) =>
        preferences.SetAsync(PanelKey, shown ? "project" : "connections", cancellationToken);

    public async Task<Result<string>> AddConnectionAsync(Guid projectId, ConnectionId connectionId, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(connectionId, cancellationToken).ConfigureAwait(false);
        if (profile.IsFailure)
        {
            return profile.Error!;
        }

        var alias = string.Empty;
        var changed = await ChangeAsync(
            projectId,
            details =>
            {
                // The suggested alias names the kind of database only: the name of the profile may tell about the infrastructure.
                var kind = connectors.TryGet(profile.Value.ConnectorId, out var connector)
                    ? connector.Descriptor.DisplayName
                    : profile.Value.ConnectorId.Value;
                var number = 1;
                do
                {
                    alias = string.Create(CultureInfo.InvariantCulture, $"{kind} {number++}");
                }
                while (details.Manifest.Connections.Any(c => Same(c.Alias, alias)));

                return details.Manifest with
                {
                    Connections = [.. details.Manifest.Connections, new ProjectConnectionAlias(alias, profile.Value.ConnectorId.Value)],
                };
            },
            cancellationToken).ConfigureAwait(false);
        if (changed.IsFailure)
        {
            return changed.Error!;
        }

        var linked = await projects.SetLinkAsync(projectId, alias, connectionId, cancellationToken).ConfigureAwait(false);
        return linked.IsFailure ? linked.Error! : alias;
    }

    public async Task<Result<Unit>> LinkAsync(Guid projectId, string alias, ConnectionId connectionId, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error!;
        }

        var declared = read.Value.Manifest.Connections.FirstOrDefault(c => c.Alias == alias);
        var profile = await profiles.GetAsync(connectionId, cancellationToken).ConfigureAwait(false);
        if (profile.IsFailure)
        {
            return profile.Error!;
        }

        return declared is null || declared.ConnectorId != profile.Value.ConnectorId.Value
            ? Result.Failure(Error.Validation("project.connector_mismatch", "The connection is of another kind of database."))
            : await projects.SetLinkAsync(projectId, alias, connectionId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<Unit>> RenameAliasAsync(Guid projectId, string alias, string newAlias, CancellationToken cancellationToken)
    {
        if (!IsName(newAlias))
        {
            return Result.Failure(Error.Validation("project.name_invalid", "Give a name of up to 100 characters."));
        }

        var name = newAlias.Trim();
        var links = await projects.GetLinksAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (links.IsFailure)
        {
            return Result.Failure(links.Error!);
        }

        var taken = false;
        var changed = await ChangeAsync(
            projectId,
            details =>
            {
                taken = details.Manifest.Connections.Any(c => c.Alias != alias && Same(c.Alias, name));
                return taken
                    ? details.Manifest
                    : details.Manifest with
                    {
                        Connections = [.. details.Manifest.Connections.Select(c => c.Alias == alias ? c with { Alias = name } : c)],
                        Scripts = [.. details.Manifest.Scripts.Select(s => s.Connection == alias ? s with { Connection = name } : s)],
                    };
            },
            cancellationToken).ConfigureAwait(false);
        if (changed.IsFailure || taken)
        {
            return taken ? Result.Failure(Error.Conflict("project.name_taken", "There is already a connection with this name.")) : changed;
        }

        if (name == alias || !links.Value.TryGetValue(alias, out var connection))
        {
            return Result.Success();
        }

        var removed = await projects.SetLinkAsync(projectId, alias, null, cancellationToken).ConfigureAwait(false);
        return removed.IsFailure ? removed : await projects.SetLinkAsync(projectId, name, connection, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<Unit>> RemoveConnectionAsync(Guid projectId, string alias, CancellationToken cancellationToken)
    {
        var changed = await ChangeAsync(
            projectId,
            details => details.Manifest with
            {
                Connections = [.. details.Manifest.Connections.Where(c => c.Alias != alias)],
                Scripts = [.. details.Manifest.Scripts.Where(s => s.Connection != alias)],
            },
            cancellationToken).ConfigureAwait(false);
        return changed.IsFailure ? changed : await projects.SetLinkAsync(projectId, alias, null, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<Unit>> SetScriptConnectionAsync(Guid projectId, string path, string? alias, CancellationToken cancellationToken) =>
        ChangeAsync(
            projectId,
            details =>
            {
                var others = details.Manifest.Scripts.Where(s => !Same(s.Path, path));
                return details.Manifest with
                {
                    Scripts = alias is null || details.Manifest.Connections.All(c => c.Alias != alias)
                        ? [.. others]
                        : [.. others, new ProjectScript(path.Replace('\\', '/'), alias)],
                };
            },
            cancellationToken);

    // Rewrites the project file, never one that is invalid or from a newer version.
    private async Task<Result<Unit>> ChangeAsync(
        Guid projectId, Func<ProjectDetailsDto, ProjectManifest> change, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(projectId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return Result.Failure(read.Error!);
        }

        return read.Value.ReadOnly
            ? Result.Failure(Error.Conflict("project.manifest_read_only", "The project file cannot be rewritten."))
            : await files.WriteManifestAsync(read.Value.Project.RootPath, change(read.Value), cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<Result<ProjectDto>> FindAsync(IProjectRepository projects, Guid id, CancellationToken cancellationToken)
    {
        var list = await projects.ListAsync(cancellationToken).ConfigureAwait(false);
        return list.IsFailure
            ? list.Error!
            : list.Value.FirstOrDefault(p => p.Id == id) is { } project
                ? project
                : Error.NotFound("project.not_found", "The project is no longer in the list.");
    }

    private static bool IsName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength && !name.Any(char.IsControl);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
