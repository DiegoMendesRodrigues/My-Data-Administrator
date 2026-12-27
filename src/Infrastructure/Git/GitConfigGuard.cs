using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>One entry of the configuration.</summary>
internal sealed record GitConfigEntry(string Scope, string Key, string Value);

/// <summary>
/// Allows only the local configuration that neither runs a program nor changes where data goes (ADR-MDA-087). Everything else
/// blocks the project; turning dangerous keys off is not enough, as each version of Git may add one.
/// </summary>
internal static partial class GitConfigGuard
{
    [GeneratedRegex(
        @"^(core\.(repositoryformatversion|filemode|bare|logallrefupdates|symlinks|ignorecase|precomposeunicode|autocrlf|eol|safecrlf|longpaths|protectntfs|protecthfs|quotepath|hookspath|untrackedcache|fscache|compression|abbrev)"
        + @"|remote\..+\.(url|fetch|pushurl|prune|tagopt|gh-resolved|push)"
        + @"|branch\..+\.(remote|merge|rebase|pushremote|description|vscode-merge-base)"
        + @"|user\.(name|email|signingkey)|extensions\.(objectformat|refstorage|worktreeconfig)|pull\.(rebase|ff)"
        + @"|push\.(default|autosetupremote)|commit\.gpgsign|tag\.gpgsign|init\.defaultbranch|lfs\.repositoryformatversion"
        + @"|submodule\..+\.(url|active))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Allowed();

    /// <summary>Reads the output of <c>config --list --show-scope --includes -z</c>.</summary>
    public static IReadOnlyList<GitConfigEntry> Parse(string output)
    {
        var fields = output.Split('\0');
        var entries = new List<GitConfigEntry>();
        for (var i = 0; i + 1 < fields.Length; i += 2)
        {
            var line = fields[i + 1].IndexOf('\n');
            entries.Add(line < 0
                ? new GitConfigEntry(fields[i], fields[i + 1], "true")
                : new GitConfigEntry(fields[i], fields[i + 1][..line], fields[i + 1][(line + 1)..]));
        }

        return entries;
    }

    /// <summary>The entries of the repository that are not allowed.</summary>
    public static IReadOnlyList<GitConfigEntry> Blocked(IEnumerable<GitConfigEntry> entries) =>
        [.. entries.Where(e => e.Scope is "local" or "worktree")
            .Where(e => !Allowed().IsMatch(e.Key) || (e.Key.Equals("core.bare", StringComparison.OrdinalIgnoreCase) && e.Value != "false"))];

    /// <summary>The hash that stands for a set of blocked entries; null when one of them can never be trusted.</summary>
    public static string? Hash(IReadOnlyList<GitConfigEntry> blocked) =>
        blocked.Any(e => e.Key.StartsWith("hook.", StringComparison.OrdinalIgnoreCase))
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                string.Join('\0', blocked.Select(e => e.Scope + "\n" + e.Key + "\n" + e.Value).Order(StringComparer.Ordinal)))));
}
