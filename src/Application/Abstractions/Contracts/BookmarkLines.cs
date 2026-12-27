using System.Security.Cryptography;
using System.Text;

namespace MyDataAdministrator.Application.Contracts.Projects;

/// <summary>Where a marked line is after its file changed (ADR-MDA-085). The text of the line is never stored, only its hash.</summary>
public static class BookmarkLines
{
    /// <summary>How far from the stored number a line is looked for.</summary>
    public const int Reach = 200;

    /// <summary>The most bookmarks of one file.</summary>
    public const int MaxPerFile = 200;

    /// <summary>The hash of a line, ignoring the spaces at its ends.</summary>
    public static string Hash(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line.Trim())));
    }

    /// <summary>
    /// The line that has the hash, nearest to <paramref name="line"/> (both from 1). Without it, the stored number, held inside the
    /// file, with <c>Found</c> false.
    /// </summary>
    public static (int Line, bool Found) Locate(Func<int, string> textOf, int lineCount, int line, string hash)
    {
        ArgumentNullException.ThrowIfNull(textOf);
        for (var distance = 0; distance <= Reach; distance++)
        {
            foreach (var candidate in new[] { line - distance, line + distance })
            {
                if (candidate >= 1 && candidate <= lineCount && Hash(textOf(candidate)) == hash)
                {
                    return (candidate, true);
                }
            }
        }

        return (Math.Clamp(line, 1, Math.Max(1, lineCount)), false);
    }
}
