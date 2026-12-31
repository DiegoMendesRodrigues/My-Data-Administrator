using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Git;

namespace MyDataAdministrator.Application.Git;

/// <summary>
/// Looks at what is about to be published (ADR-MDA-087). It prevents mistakes and guarantees nothing: it has false positives and
/// false negatives. The value found is never returned.
/// </summary>
internal sealed partial class PublicationScanner(ISqlCredentialDetector credentials)
{
    private const int DataRows = 100;
    private const int LargeFile = 5 * 1024 * 1024;
    private const int MaxFindings = 200;

    private static readonly string[] DataExtensions =
        [".db", ".sqlite", ".sqlite3", ".duckdb", ".mdf", ".bak", ".dump", ".csv", ".tsv", ".xlsx", ".jsonl", ".parquet"];

    [GeneratedRegex("-----BEGIN [A-Z ]*PRIVATE KEY-----")]
    private static partial Regex PrivateKey();

    [GeneratedRegex(@"\b(AKIA[0-9A-Z]{16}|gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{22,}|glpat-[A-Za-z0-9_-]{20,}|xox[baprs]-[A-Za-z0-9-]{10,}|AIza[0-9A-Za-z_-]{35}|sk-(ant-)?[A-Za-z0-9_-]{32,})")]
    private static partial Regex Token();

    // The lines come from files that are not trusted and may have megabytes: these run in linear time, whatever the text.
    private const RegexOptions Linear = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    private static readonly Regex AddressWithPassword = new(@"[a-z][a-z0-9+.-]*://[^/\s:@'""]+:[^/\s@'""]+@", Linear);

    private static readonly Regex SqlPassword = new(@"\b(PASSWORD\s*=?\s*|IDENTIFIED\s+BY\s+)N?'[^']+'", Linear);

    private static readonly Regex ConnectionPassword = new(
        @"(\b(Server|Host|Data Source)\s*=.*\b(Pwd|Password)\s*=\s*[^;\s'""]+)|(\b(Pwd|Password)\s*=\s*[^;\s'""]+.*;\s*(Server|Host|Data Source)\s*=)", Linear);

    [GeneratedRegex(@"^\s*(INSERT\s+INTO\b|\(.*\)\s*[,;]\s*$)", RegexOptions.IgnoreCase)]
    private static partial Regex DataRow();

    private readonly Dictionary<string, (bool Sql, int Rows, long Size)> _sizes = new(StringComparer.Ordinal);
    private readonly Dictionary<PublicationRisk, List<PublicationFinding>> _findings = [];

    /// <summary>Checks one line; the lines come as the difference is read, so nothing of them is kept.</summary>
    public void Add(GitAddedLine line)
    {
        var file = _sizes.TryGetValue(line.Path, out var known) ? known : (Sql: line.Path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase), Rows: 0, Size: 0L);
        _sizes[line.Path] = (file.Sql, file.Rows + (DataRow().IsMatch(line.Text) ? 1 : 0), file.Size + line.Text.Length + 1);

        var rule = PrivateKey().IsMatch(line.Text) ? "private_key"
            : Token().IsMatch(line.Text) ? "token"
            : AddressWithPassword.IsMatch(line.Text) ? "address_password"
            : SqlPassword.IsMatch(line.Text) ? "sql_password"
            : ConnectionPassword.IsMatch(line.Text) ? "connection_password"
            : null;
        if (rule is not null)
        {
            Found(new PublicationFinding(PublicationRisk.Secret, line.Path, line.Line, rule));
        }
        else if (file.Sql && credentials.MayContainCredentials(line.Text))
        {
            Found(new PublicationFinding(PublicationRisk.Credential, line.Path, line.Line, "credential"));
        }
    }

    /// <summary>What was found, the most serious first.</summary>
    public IReadOnlyList<PublicationFinding> Finish(GitOutgoingDto outgoing)
    {
        foreach (var path in outgoing.Files.Where(p => DataExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)))
        {
            Found(new PublicationFinding(PublicationRisk.Data, path, 0, "data_file"));
        }

        foreach (var (path, (_, rows, size)) in _sizes)
        {
            if (rows >= DataRows)
            {
                Found(new PublicationFinding(PublicationRisk.Data, path, 0, "rows"));
            }

            if (size > LargeFile)
            {
                Found(new PublicationFinding(PublicationRisk.Data, path, 0, "large_file"));
            }
        }

        foreach (var path in outgoing.NotRead)
        {
            Found(new PublicationFinding(PublicationRisk.NotChecked, path, 0, "not_read"));
        }

        return [.. _findings.OrderBy(f => f.Key).SelectMany(f => f.Value).Take(MaxFindings)];
    }

    // No more than can be shown is kept of each kind.
    private void Found(PublicationFinding finding)
    {
        if (!_findings.TryGetValue(finding.Risk, out var list))
        {
            _findings[finding.Risk] = list = [];
        }

        if (list.Count < MaxFindings)
        {
            list.Add(finding);
        }
    }
}
