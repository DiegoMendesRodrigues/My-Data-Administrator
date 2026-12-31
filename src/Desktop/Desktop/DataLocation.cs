using System.Text.Json;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Desktop;

/// <summary>What the pointer file says: the chosen folder and, until it is done, where to copy the database from.</summary>
internal sealed record DataPointer(string Path, string? CopyFrom = null);

/// <summary>
/// The data folder chosen in the preferences (ADR-MDA-055): a small pointer file in the default folder, read before anything else
/// opens. The copy to the new folder happens at the next start, with the database closed; the old folder is never touched.
/// </summary>
internal sealed class DataLocation(string defaultDirectory, string currentDirectory, bool overridden) : IDataLocationService
{
    private const string PointerName = "data-location.json";
    private const string DatabaseName = "mda.db";

    public bool IsOverridden => overridden;

    public string ConfiguredFolder => overridden ? currentDirectory : Read(defaultDirectory)?.Path ?? defaultDirectory;

    public DataFolderResult Change(string folder)
    {
        if (overridden || !Path.IsPathFullyQualified(folder))
        {
            return new(DataFolderProblem.NotAbsolute);
        }

        try
        {
            var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var current = Path.TrimEndingDirectorySeparator(currentDirectory);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (target.StartsWith(current + Path.DirectorySeparatorChar, comparison))
            {
                return new(DataFolderProblem.InsideCurrent);
            }

            var same = string.Equals(target, current, comparison);
            if (!same)
            {
                CreateForThisUser(target);
                var probe = Path.Combine(target, Path.GetRandomFileName());
                File.WriteAllBytes(probe, []);
                File.Delete(probe);
            }

            var hasDatabase = !same && File.Exists(Path.Combine(target, DatabaseName));
            Write(defaultDirectory, new DataPointer(same ? current : target, same || hasDatabase ? null : current));
            return new(DataFolderProblem.None, hasDatabase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new(DataFolderProblem.NotWritable);
        }
    }

    /// <summary>The pointer of the default folder; null when there is none or it cannot be read as one.</summary>
    public static DataPointer? Read(string defaultDirectory)
    {
        var file = Path.Combine(defaultDirectory, PointerName);
        if (!File.Exists(file))
        {
            return null;
        }

        var pointer = JsonSerializer.Deserialize<DataPointer>(File.ReadAllText(file));
        return pointer is { Path: { Length: > 0 } path } && Path.IsPathFullyQualified(path) ? pointer : null;
    }

    public static void Write(string defaultDirectory, DataPointer pointer)
    {
        CreateForThisUser(defaultDirectory);
        var file = Path.Combine(defaultDirectory, PointerName);
        using var output = new AtomicFile(file);
        File.WriteAllText(output.TemporaryPath, JsonSerializer.Serialize(pointer));
        output.Commit();
    }

    /// <summary>Forgets the chosen folder. No data is moved or removed.</summary>
    public static void Reset(string defaultDirectory) => File.Delete(Path.Combine(defaultDirectory, PointerName));

    /// <summary>
    /// Runs the pending copy, if any. The copy is made under another name and renamed when complete, so an interrupted one never
    /// leaves half a database; a folder that already has a database keeps it.
    /// </summary>
    public static void CopyPending(string defaultDirectory)
    {
        if (Read(defaultDirectory) is not { CopyFrom: { } from } pointer)
        {
            return;
        }

        var source = Path.Combine(from, DatabaseName);
        var target = Path.Combine(pointer.Path, DatabaseName);
        if (!File.Exists(target))
        {
            if (!File.Exists(source))
            {
                throw new FileNotFoundException("The database to copy was not found.", source);
            }

            var copying = target + ".copying";
            File.Delete(copying);
            if (LocalDatabaseProtection.IsPlain(source))
            {
                LocalDatabaseCopy.Copy(source, copying);
            }
            else
            {
                // Encrypted (ADR-MDA-053): there is no key yet and the application is closed, so the files are copied as they are.
                File.Copy(source, copying);
                CopyIfExists(source + "-wal", target + "-wal");
            }

            CopyIfExists(source + ".keyref", target + ".keyref");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(copying, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.Move(copying, target);
        }

        Write(defaultDirectory, pointer with { CopyFrom = null });
    }

    private static void CopyIfExists(string source, string target)
    {
        if (File.Exists(source))
        {
            File.Copy(source, target, overwrite: true);
        }
    }

    private static void CreateForThisUser(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
