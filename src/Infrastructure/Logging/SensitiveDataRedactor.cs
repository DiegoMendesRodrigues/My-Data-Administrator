using System.Text.RegularExpressions;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.Infrastructure.Logging;

/// <summary>Regex-based <see cref="ISensitiveDataRedactor"/>.</summary>
public sealed partial class SensitiveDataRedactor : ISensitiveDataRedactor
{
    /// <summary>Text that replaces every secret.</summary>
    public const string Mask = "***";

    /// <inheritdoc />
    public string Redact(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        try
        {
            return RedactAll(value);
        }
        catch (RegexMatchTimeoutException)
        {
            // A text that could not be checked in time is not written.
            return Mask;
        }
    }

    private static string RedactAll(string value)
    {
        var result = KeyValueSecret().Replace(value, m => m.Groups["prefix"].Value + MaskKeepingQuotes(m.Groups["value"].Value));
        result = AuthorizationHeader().Replace(result, m => m.Groups["prefix"].Value + Mask);
        result = UriCredentials().Replace(result, m => m.Groups["scheme"].Value + m.Groups["user"].Value + ":" + Mask + "@");
        result = ApiKeyShape().Replace(result, Mask);
        result = GitHubTokenShape().Replace(result, Mask);
        return result;
    }

    private static string MaskKeepingQuotes(string value) =>
        value.Length > 0 && value[0] is '"' or '\'' ? value[0] + Mask + value[0] : Mask;

    // password=..., "pwd": "...", DB_PASSWORD=..., access_token=..., api-key=... (a quoted value ends at its own closing quote, not at a
    // doubled or escaped one; any other goes up to ; & , whitespace or quote).
    [GeneratedRegex(
        """(?<prefix>(?<![A-Za-z0-9])(?:password|passwd|passphrase|pwd|secret|client[_-]?secret|token|access[_-]?token|refresh[_-]?token|api[_-]?key|access[_-]?key|account[_-]?key|shared[_-]?access[_-]?key|sas)["']?\s*[=:]\s*)(?<value>"(?:[^"\\]|\\.|"")*"?|'(?:[^'\\]|\\.|'')*'?|[^;&,\s"']+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex KeyValueSecret();

    [GeneratedRegex(
        """(?<prefix>\bAuthorization\s*[:=]\s*(?:Bearer|Basic|Token|Digest)?\s*)[^\s;,"']+""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AuthorizationHeader();

    // Keys of the AI providers, wherever they show up.
    [GeneratedRegex("""\bsk-[A-Za-z0-9_-]{16,}""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex ApiKeyShape();

    // Tokens of GitHub (ADR-MDA-105).
    [GeneratedRegex("""\b(gh[pousr]_[A-Za-z0-9]{16,}|github_pat_[A-Za-z0-9_]{22,})""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex GitHubTokenShape();

    [GeneratedRegex(
        """(?<scheme>\b[a-z][a-z0-9+.-]*://)(?<user>[^:/@\s]*):[^@/\s]+@""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex UriCredentials();
}
