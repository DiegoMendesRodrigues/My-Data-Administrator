namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>
/// Files inside <c>.git</c> that send Git to another place before any configuration is read (ADR-MDA-087): on Windows a network
/// path there makes Git sign in to the server of someone else with the user's account.
/// </summary>
internal static class GitStorageGuard
{
    private const int MaxDepth = 5; // Git gives up at this depth too.
    private const int MaxFileBytes = 64 * 1024;

    /// <summary>The names of the files that are not allowed; empty when there is none. They can never be trusted.</summary>
    public static IReadOnlyList<string> Blocked(string root)
    {
        var git = Path.Combine(root, ".git");
        var blocked = new List<string>();

        // Only the folder of a linked worktree has it, and that is never the .git of a project.
        if (Path.Exists(Path.Combine(git, "commondir")))
        {
            blocked.Add(".git/commondir");
        }

        if (!SafeAlternates(Path.Combine(git, "objects"), MaxDepth))
        {
            blocked.Add(".git/objects/info/alternates");
        }

        foreach (var entry in Directory.Exists(git) ? new DirectoryInfo(git).EnumerateFileSystemInfos() : [])
        {
            if (entry.LinkTarget is { } target && IsNetwork(target))
            {
                blocked.Add(".git/" + entry.Name);
            }
        }

        return blocked;
    }

    // The objects of another folder may point to a third one, and Git follows.
    private static bool SafeAlternates(string objects, int depth)
    {
        var file = new FileInfo(Path.Combine(objects, "info", "alternates"));
        if (!file.Exists)
        {
            return true;
        }

        if (depth == 0 || file.Length > MaxFileBytes || file.LinkTarget is { } link && IsNetwork(link))
        {
            return false;
        }

        foreach (var line in File.ReadLines(file.FullName).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#'))
        {
            // A quoted path carries escapes that only Git reads.
            if (line[0] == '"' || line.Contains('\0', StringComparison.Ordinal) || IsNetwork(line)
                || !SafeAlternates(Path.GetFullPath(line, Path.GetFullPath(objects)), depth - 1))
            {
                return false;
            }
        }

        return true;
    }

    // Two separators, or the form of the system itself (\??\UNC\server), which Windows takes as it is.
    private static bool IsNetwork(string path)
    {
        var plain = path.Replace('\\', '/');
        return plain.StartsWith("//", StringComparison.Ordinal) || plain.StartsWith("/??/", StringComparison.Ordinal);
    }
}
