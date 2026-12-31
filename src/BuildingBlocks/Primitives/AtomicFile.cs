namespace MyDataAdministrator.BuildingBlocks;

/// <summary>
/// A file written beside its destination and renamed at the end, so that a failure never leaves half a file (component C4 of
/// the Phase 11 plan). Dispose removes the temporary file when it was not committed.
/// </summary>
public sealed class AtomicFile(string path) : IDisposable
{
    /// <summary>Where to write.</summary>
    public string TemporaryPath { get; } = TemporaryFor(path);

    /// <summary>A hidden name, unique, in the folder of <paramref name="path"/>.</summary>
    public static string TemporaryFor(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        return Path.Combine(folder, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
    }

    /// <summary>Renames the temporary file to its destination.</summary>
    public void Commit(bool overwrite = true) => File.Move(TemporaryPath, path, overwrite);

    /// <inheritdoc />
    public void Dispose() => TryDelete(TemporaryPath);

    /// <summary>Removes a file that is no longer needed; one that cannot be removed stays, and a ".tmp" is visible as such.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What the caller was doing matters more than a leftover.
        }
    }
}
