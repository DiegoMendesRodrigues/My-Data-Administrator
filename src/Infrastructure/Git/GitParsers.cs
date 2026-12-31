using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Contracts.Git;

namespace MyDataAdministrator.Infrastructure.Git;

/// <summary>Reads the machine formats of Git; nothing depends on translated text.</summary>
internal static class GitParsers
{
    /// <summary>The output of <c>status --porcelain=v2 --branch -z</c>.</summary>
    public static GitStatusDto Status(string output, GitOperation operation, IReadOnlyList<GitRemote> remotes)
    {
        var (branch, detached, commits, upstream, ahead, behind) = (string.Empty, false, true, (string?)null, 0, 0);
        var changes = new List<GitFileChange>();
        var fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            if (field.StartsWith("# branch.oid ", StringComparison.Ordinal))
            {
                commits = !field.EndsWith("(initial)", StringComparison.Ordinal);
            }
            else if (field.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                branch = field[14..];
                detached = branch == "(detached)";
            }
            else if (field.StartsWith("# branch.upstream ", StringComparison.Ordinal))
            {
                upstream = field[18..];
            }
            else if (field.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                var parts = field.Split(' ');
                ahead = int.Parse(parts[2], CultureInfo.InvariantCulture);
                behind = -int.Parse(parts[3], CultureInfo.InvariantCulture);
            }
            else if (field.StartsWith("? ", StringComparison.Ordinal))
            {
                changes.Add(new GitFileChange(field[2..], null, ' ', '?', false));
            }
            else if (field.Length > 4 && field[0] is '1' or '2' or 'u')
            {
                var skip = field[0] switch { '1' => 8, '2' => 9, _ => 10 };
                var parts = field.Split(' ', skip + 1);
                var (index, work) = (Letter(parts[1][0]), Letter(parts[1][1]));
                var old = field[0] == '2' && i + 1 < fields.Length ? fields[++i] : null;
                changes.Add(new GitFileChange(parts[skip], old, index, work, field[0] == 'u'));
            }
        }

        return new GitStatusDto(branch, detached, commits, upstream, ahead, behind, operation, changes, remotes);
    }

    private static char Letter(char c) => c == '.' ? ' ' : c;

    /// <summary>The output of <c>log -z</c> with fields separated by the unit separator.</summary>
    public static IReadOnlyList<GitCommitDto> Log(string output) =>
        [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => r.TrimStart('\n').Split('\u001f'))
            .Where(f => f.Length >= 4)
            .Select(f => new GitCommitDto(f[0], f[1], Date(f[2]), f[3]))];

    // Whoever made the commit chose its date and time zone, and Git keeps what .NET cannot represent.
    private static DateTimeOffset Date(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : DateTimeOffset.UnixEpoch;

    /// <summary>The output of <c>diff-tree --name-status -z</c>.</summary>
    public static IReadOnlyList<GitCommitFileDto> NameStatus(string output)
    {
        var fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var files = new List<GitCommitFileDto>();
        for (var i = 0; i + 1 < fields.Length; i += 2)
        {
            var status = fields[i][0];
            if (status is 'R' or 'C' && i + 2 < fields.Length)
            {
                files.Add(new GitCommitFileDto(status, fields[i + 2], fields[i + 1]));
                i++;
            }
            else
            {
                files.Add(new GitCommitFileDto(status, fields[i + 1], null));
            }
        }

        return files;
    }

    /// <summary>The added lines of a unified diff with no context, and the lines of the messages between a commit and its first file.</summary>
    public static GitOutgoingDto Added(string diff, bool truncated)
    {
        var lines = new List<GitAddedLine>();
        var files = new HashSet<string>(StringComparer.Ordinal);
        var notRead = new HashSet<string>(StringComparer.Ordinal);
        var (path, number, commits, header, message) = (string.Empty, 0, 0, true, false);
        foreach (var raw in diff.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("commit:", StringComparison.Ordinal))
            {
                commits++;
                (message, number) = (true, 1);
            }
            else if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                var at = line.LastIndexOf(" b/", StringComparison.Ordinal);
                path = at < 0 ? line : line[(at + 3)..].TrimEnd('"');
                files.Add(path);
                (header, message) = (true, false);
            }
            else if (message)
            {
                if (line.Length > 1)
                {
                    lines.Add(new GitAddedLine(GitAddedLine.Message, number, line[1..]));
                }

                number++;
            }
            else if (line.StartsWith("Binary files ", StringComparison.Ordinal))
            {
                notRead.Add(path);
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                var plus = line.IndexOf('+', StringComparison.Ordinal);
                var end = line.AsSpan(plus + 1).IndexOfAny(',', ' ');
                number = int.Parse(line.AsSpan(plus + 1, end), CultureInfo.InvariantCulture);
                header = false;
            }
            else if (!header && line.StartsWith('+'))
            {
                lines.Add(new GitAddedLine(path, number++, line[1..]));
            }
        }

        if (truncated)
        {
            notRead.Add(string.Empty);
        }

        // The full object names of the diff stand for every content, binary files included.
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(diff)));
        return new GitOutgoingDto(lines, [.. files], [.. notRead], commits, digest);
    }
}
