using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Git;

namespace MyDataAdministrator.Application.Git;

/// <summary>
/// Looks at what is about to be published (ADR-MDA-087). It prevents mistakes and guarantees nothing: it has false positives and
/// false negatives. The value found is never returned.
/// </summary>
internal static partial class PublicationScanner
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

    public static IReadOnlyList<PublicationFinding> Scan(GitOutgoingDto outgoing, ISqlCredentialDetector credentials)
    {
        var findings = new List<PublicationFinding>();
        foreach (var path in outgoing.Files.Where(p => DataExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)))
        {
            findings.Add(new PublicationFinding(PublicationRisk.Data, path, 0, "data_file"));
        }

        foreach (var file in outgoing.Lines.GroupBy(l => l.Path))
        {
            var sql = file.Key.EndsWith(".sql", StringComparison.OrdinalIgnoreCase);
            var (rows, size) = (0, 0L);
            foreach (var line in file)
            {
                size += line.Text.Length + 1;
                if (DataRow().IsMatch(line.Text))
                {
                    rows++;
                }

                var rule = PrivateKey().IsMatch(line.Text) ? "private_key"
                    : Token().IsMatch(line.Text) ? "token"
                    : AddressWithPassword.IsMatch(line.Text) ? "address_password"
                    : SqlPassword.IsMatch(line.Text) ? "sql_password"
                    : ConnectionPassword.IsMatch(line.Text) ? "connection_password"
                    : null;
                if (rule is not null)
                {
                    findings.Add(new PublicationFinding(PublicationRisk.Secret, file.Key, line.Line, rule));
                }
                else if (sql && credentials.MayContainCredentials(line.Text))
                {
                    findings.Add(new PublicationFinding(PublicationRisk.Credential, file.Key, line.Line, "credential"));
                }
            }

            if (rows >= DataRows)
            {
                findings.Add(new PublicationFinding(PublicationRisk.Data, file.Key, 0, "rows"));
            }

            if (size > LargeFile)
            {
                findings.Add(new PublicationFinding(PublicationRisk.Data, file.Key, 0, "large_file"));
            }
        }

        findings.AddRange(outgoing.NotRead.Select(p => new PublicationFinding(PublicationRisk.NotChecked, p, 0, "not_read")));
        return [.. findings.OrderBy(f => f.Risk).Take(MaxFindings)];
    }
}
