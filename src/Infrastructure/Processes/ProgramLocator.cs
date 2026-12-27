namespace MyDataAdministrator.Infrastructure.Processes;

/// <summary>Finds a program only in absolute folders, so that the current folder never decides what runs.</summary>
public static class ProgramLocator
{
    /// <summary>
    /// The full path of the first of <paramref name="programs"/> found in <paramref name="folder"/> or in the folders of
    /// <paramref name="searchPath"/>. On Windows only <c>.exe</c>: a <c>.cmd</c> or <c>.bat</c> goes through the command prompt,
    /// which reads the arguments again.
    /// </summary>
    public static string? Find(IReadOnlyList<string> programs, string? folder, string? searchPath, Func<string, bool> exists, bool windows)
    {
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(exists);
        var suffix = windows ? ".exe" : string.Empty;
        var folders = (searchPath ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (!string.IsNullOrWhiteSpace(folder))
        {
            folders.Insert(0, folder.Trim());
        }

        var absolute = folders.Where(f => windows ? f.Length > 2 && f[1] == ':' : f.Length > 0 && f[0] == '/').ToArray();
        return (from candidate in absolute
                from program in programs
                let path = candidate.TrimEnd('/', '\\') + (windows ? "\\" : "/") + program + suffix
                where exists(path)
                select path).FirstOrDefault();
    }
}
