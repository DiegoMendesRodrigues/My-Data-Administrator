using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Projects;
using MyDataAdministrator.Application.Contracts.Projects;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Infrastructure.Projects;

/// <summary>
/// Files of a project folder (ADR-MDA-085 and ADR-MDA-087). The folder is treated as hostile even when the user chose it.
/// </summary>
internal sealed class ProjectFileStore(string dataDirectory, string homeDirectory) : IProjectFileStore
{
    internal const string ManifestName = "mda-project.json";
    internal const int MaxEntries = 10_000;
    internal const int MaxDepth = 20;
    internal const long MaxFileBytes = 64L * 1024 * 1024;

    private const string GitIgnore =
        "*.db\n*.sqlite*\n*.duckdb\n*.mdf\n*.bak\n*.dump\n*.csv\n*.tsv\n*.xlsx\n*.jsonl\n*.parquet\n*.env\n*.pem\n*.pfx\n*.key\n*.tmp\n";

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public string DefaultFolder => Path.Combine(homeDirectory, "MyDataAdministrator", "Projetos");

    public Result<string> ValidateRoot(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder.Trim()))
        {
            return Error.Validation("project.folder_invalid", "Choose a folder by its full path.");
        }

        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Error.Validation("project.folder_invalid", "The folder name is not valid.");
        }

        // A project versions everything under it: the data folder (mda.db) must be neither inside it nor around it.
        var data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        var home = Path.TrimEndingDirectorySeparator(Path.GetFullPath(homeDirectory));
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty), PathComparison)
            || Contains(full, home) || Contains(full, data) || Contains(data, full))
        {
            return Error.Validation("project.folder_refused", "This folder cannot be a project: choose a folder of its own.");
        }

        return full;
    }

    // Whether "inner" is "outer" or lies under it.
    private static bool Contains(string outer, string inner) =>
        string.Equals(outer, inner, PathComparison)
        || inner.StartsWith(Path.TrimEndingDirectorySeparator(outer) + Path.DirectorySeparatorChar, PathComparison);

    public Result<string> Resolve(string root, string relativePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 1_024)
        {
            return Refused();
        }

        var parts = relativePath.Replace('\\', '/').Split('/');
        if (parts.Length > MaxDepth || !parts.All(IsSafeName))
        {
            return Refused();
        }

        var current = Path.GetFullPath(root);
        foreach (var part in parts)
        {
            current = Path.Combine(current, part);
            if (IsLink(current))
            {
                return new Error("project.link_refused", "Links are not opened.", ErrorCategory.Authorization);
            }
        }

        return Contains(Path.GetFullPath(root), Path.GetFullPath(current)) ? Path.GetFullPath(current) : Refused();

        static Error Refused() => Error.Validation("project.path_refused", "This name is not accepted inside a project.");
    }

    /// <summary>Whether a single name of a path is accepted on every supported system.</summary>
    internal static bool IsSafeName(string name)
    {
        if (name.Length is 0 or > 200 || name is "." or ".." || name[^1] is '.' or ' ')
        {
            return false;
        }

        if (name.Any(c => char.IsControl(c) || c is ':' or '<' or '>' or '"' or '|' or '?' or '*' or '/' or '\\' || IsDirectionMark(c)))
        {
            return false;
        }

        // ".git" in any case, and its short form on NTFS.
        if (name.Equals(".git", StringComparison.OrdinalIgnoreCase) || name.StartsWith("git~", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var stem = name.Split('.')[0].TrimEnd(' ');
        return !ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase);
    }

    // Marks that reorder or hide text, and could disguise the extension of a file.
    private static bool IsDirectionMark(char c) => c is >= '\u200B' and <= '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\uFEFF';

    private static bool IsLink(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return info.LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // What cannot be checked is not followed.
        }
    }

    public Task<Result<ProjectTree>> ListAsync(string root, CancellationToken cancellationToken) =>
        Task.Run(() => List(root, cancellationToken), CancellationToken.None);

    private static Result<ProjectTree> List(string root, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root))
        {
            return Error.NotFound("project.folder_missing", "The folder of the project no longer exists.");
        }

        var entries = new List<ProjectEntry>();
        var truncated = false;
        var pending = new Queue<(DirectoryInfo Folder, string Prefix, int Depth)>();
        pending.Enqueue((new DirectoryInfo(root), string.Empty, 1));
        while (pending.TryDequeue(out var next))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Result<ProjectTree>.Cancelled();
            }

            try
            {
                foreach (var item in next.Folder.EnumerateFileSystemInfos())
                {
                    if (item.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (entries.Count >= MaxEntries)
                    {
                        return new ProjectTree(Sort(entries), Truncated: true);
                    }

                    var link = item.LinkTarget is not null;
                    var folder = item is DirectoryInfo;
                    var path = next.Prefix + item.Name;
                    entries.Add(new ProjectEntry(path, folder, link, !folder && !link && item is FileInfo file ? file.Length : 0));
                    if (folder && !link)
                    {
                        if (next.Depth < MaxDepth)
                        {
                            pending.Enqueue(((DirectoryInfo)item, path + "/", next.Depth + 1));
                        }
                        else
                        {
                            truncated = true;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                truncated = true; // What cannot be listed is said to be missing.
            }
        }

        return new ProjectTree(Sort(entries), truncated);

        static ProjectEntry[] Sort(List<ProjectEntry> list) => [.. list.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<Result<ProjectManifest>> ReadManifestAsync(string root, CancellationToken cancellationToken)
    {
        var path = Resolve(root, ManifestName);
        if (path.IsFailure)
        {
            return path.Error!;
        }

        try
        {
            var info = new FileInfo(path.Value);
            if (!info.Exists)
            {
                return Error.NotFound("project.manifest_missing", "The folder has no project file.");
            }

            if (info.Length > ProjectManifestJson.MaxBytes)
            {
                return ProjectManifestJson.Invalid();
            }

            return ProjectManifestJson.Parse(await File.ReadAllBytesAsync(path.Value, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return IoFailed();
        }
    }

    public Task<Result<Unit>> WriteManifestAsync(string root, ProjectManifest manifest, CancellationToken cancellationToken) =>
        OnFileAsync(root, ManifestName, async path =>
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, ProjectManifestJson.Write(manifest), cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        });

    public async Task<Result<Unit>> CreateScaffoldAsync(string root, CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(root);
            foreach (var folder in new[] { "Scripts", "Modelos", "Documentos" })
            {
                var path = Resolve(root, folder);
                if (path.IsFailure)
                {
                    return path.Error!;
                }

                Directory.CreateDirectory(path.Value);
            }

            foreach (var (name, content) in new[] { (".gitignore", GitIgnore), (".gitattributes", "* text=auto\n") })
            {
                var path = Resolve(root, name);
                if (path.IsSuccess && !File.Exists(path.Value))
                {
                    await File.WriteAllTextAsync(path.Value, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
                }
            }

            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return IoFailed();
        }
    }

    public Task<Result<Unit>> WriteFileAsync(string root, string relativePath, byte[] content, CancellationToken cancellationToken) =>
        OnFileAsync(root, relativePath, async path =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        });

    public Task<Result<Unit>> CreateFileAsync(string root, string relativePath, CancellationToken cancellationToken) =>
        OnFileAsync(root, relativePath, async path =>
        {
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        });

    public Task<Result<Unit>> CreateFolderAsync(string root, string relativePath, CancellationToken cancellationToken) =>
        OnFileAsync(root, relativePath, path =>
        {
            if (Path.Exists(path))
            {
                throw new IOException("exists");
            }

            Directory.CreateDirectory(path);
            return Task.CompletedTask;
        });

    public Task<Result<Unit>> RenameAsync(string root, string from, string to, CancellationToken cancellationToken)
    {
        var source = Resolve(root, from);
        return source.IsFailure
            ? Task.FromResult<Result<Unit>>(source.Error!)
            : OnFileAsync(root, to, target =>
            {
                // A change of case only is the same file on Windows.
                if (Path.Exists(target) && !string.Equals(source.Value, target, PathComparison))
                {
                    throw new IOException("exists");
                }

                if (Directory.Exists(source.Value))
                {
                    Directory.Move(source.Value, target);
                }
                else
                {
                    File.Move(source.Value, target);
                }

                return Task.CompletedTask;
            });
    }

    public async Task<Result<string>> DuplicateAsync(string root, string relativePath, CancellationToken cancellationToken)
    {
        var source = Resolve(root, relativePath);
        if (source.IsFailure)
        {
            return source.Error!;
        }

        var normalized = relativePath.Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        var prefix = normalized[..(slash + 1)];
        var name = normalized[(slash + 1)..];
        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        try
        {
            if (new FileInfo(source.Value) is not { Exists: true, Length: <= MaxFileBytes })
            {
                return Error.Validation("project.file_too_large", "The file does not exist or is too large to copy.");
            }

            for (var number = 2; number < 1_000; number++)
            {
                var candidate = $"{prefix}{stem} ({number}){extension}";
                var target = Resolve(root, candidate);
                if (target.IsFailure)
                {
                    return target.Error!;
                }

                if (!Path.Exists(target.Value))
                {
                    File.Copy(source.Value, target.Value);
                    return candidate;
                }
            }

            return IoFailed();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return IoFailed();
        }
    }

    public Task<Result<Unit>> DeleteAsync(string root, string relativePath, CancellationToken cancellationToken)
    {
        // The last name may be a link, which is removed itself; the folders before it are checked as usual.
        var normalized = (relativePath ?? string.Empty).Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        var name = normalized[(slash + 1)..];
        var parent = slash < 0 ? Result<string>.Success(Path.GetFullPath(root)) : Resolve(root, normalized[..slash]);
        if (parent.IsFailure || !IsSafeName(name))
        {
            return Task.FromResult<Result<Unit>>(parent.Error ?? Error.Validation("project.path_refused", "This name is not accepted inside a project."));
        }

        var path = Path.Combine(parent.Value, name);
        return Task.Run(
            () =>
            {
                try
                {
                    if (Directory.Exists(path))
                    {
                        // Deleting a folder never goes through the links inside it; a link itself is only removed.
                        Directory.Delete(path, recursive: new DirectoryInfo(path).LinkTarget is null);
                    }
                    else
                    {
                        File.Delete(path);
                    }

                    return Result.Success();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Result.Failure(IoFailed());
                }
            },
            CancellationToken.None);
    }

    private async Task<Result<Unit>> OnFileAsync(string root, string relativePath, Func<string, Task> action)
    {
        var path = Resolve(root, relativePath);
        if (path.IsFailure)
        {
            return path.Error!;
        }

        try
        {
            await action(path.Value).ConfigureAwait(false);
            return Result.Success();
        }
        catch (IOException) when (Path.Exists(path.Value) && relativePath != ManifestName)
        {
            return Error.Conflict("project.name_taken", "There is already a file or folder with this name.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return IoFailed();
        }
    }

    private static Error IoFailed() => new("project.io_failed", "A file of the project could not be read or written.", ErrorCategory.Dependency);
}

/// <summary>Registration of the project files.</summary>
public static class ProjectsServiceCollectionExtensions
{
    /// <summary>Adds the project files; <paramref name="dataDirectory"/> can never be inside a project.</summary>
    public static IServiceCollection AddMdaProjects(this IServiceCollection services, string dataDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        return services.AddSingleton<IProjectFileStore>(
            new ProjectFileStore(dataDirectory, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
    }
}
