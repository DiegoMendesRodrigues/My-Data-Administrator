using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Decides whether a command may carry credentials, so the history keeps no text for it
/// (ADR-MDA-006). Conservative: when in doubt the answer is yes.
/// </summary>
/// <remarks>
/// Two independent checks, either of which is enough. The raw text is searched for credential
/// words, which also catches them inside literals and comments (for example a DuckDB
/// <c>ATTACH 'host=… password=…'</c>). The token stream catches the statements that manage
/// accounts (<c>CREATE USER</c>, <c>ALTER LOGIN</c>, <c>IDENTIFIED BY</c>…). A command the
/// tokenizer cannot finish reading counts as sensitive. This is not the log redactor, which only
/// understands <c>key=value</c> pairs.
/// </remarks>
internal sealed partial class CredentialStatementDetector : ISqlCredentialDetector
{
    private static readonly string[] RawMarkers =
    [
        "PASSWORD", "PASSWD", "PWD", "SECRET", "CREDENTIAL", "IDENTIFIED", "PASSPHRASE", "ACCESS_KEY", "ACCESSKEY", "ACCOUNT_KEY", "ACCOUNTKEY",
        "API_KEY", "APIKEY", "PRIVATE_KEY", "PRIVATE KEY", "SESSION_TOKEN", "SHAREDACCESS", "SHARED_ACCESS", "BEARER ",
        "ENCRYPTION_KEY", "ENCRYPTIONKEY", "ENCRYPTION KEY", "PARQUET_KEY", "ACCESS_TOKEN", "ACCESSTOKEN", "AUTH_TOKEN", "AUTHTOKEN", "REFRESH_TOKEN",

        // These take the password by position, with no word that says so.
        "SP_ADDLOGIN", "SP_ADDLINKEDSRVLOGIN", "SP_SETAPPROLE", "SP_ADDAPPROLE",
    ];

    /// <summary>The user part of a URL (<c>postgres://user:password@host</c>).</summary>
    [GeneratedRegex(@"://[^\s/@'""]+@", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlUser();

    private static readonly HashSet<string> AccountObjects = new(StringComparer.Ordinal) { "LOGIN", "USER", "ROLE" };

    private static readonly HashSet<string> AccountVerbs = new(StringComparer.Ordinal) { "CREATE", "ALTER" };

    /// <summary>The pragmas of the encrypted SQLite builds that take the key of the file.</summary>
    private static readonly HashSet<string> KeyPragmas = new(StringComparer.Ordinal) { "KEY", "REKEY", "HEXKEY", "HEXREKEY", "TEXTKEY", "TEXTREKEY" };

    /// <summary>Whether the command may carry credentials.</summary>
    public bool MayContainCredentials(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        foreach (var marker in RawMarkers)
        {
            if (sql.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (UrlUser().IsMatch(sql))
        {
            return true;
        }

        // The ansi profile recognises every quoting form and reads backslashes both ways; a text that is
        // not complete under either reading counts as sensitive.
        var profile = SqlLexerProfile.For(SqlDialectIds.Ansi);
        var plain = StatementScanner.Scan(sql, profile, backslashEscapes: false, collectTokens: true);
        var escaped = StatementScanner.Scan(sql, profile, backslashEscapes: true, collectTokens: true);
        if (!plain.IsComplete || !escaped.IsComplete)
        {
            return true;
        }

        return plain.Statements.Concat(escaped.Statements).Any(s => ManagesAccounts(s.Tokens));
    }

    private static bool ManagesAccounts(IReadOnlyList<SqlToken> statement)
    {
        if (statement.Count > 1 && statement[0] is { IsWord: true, Text: "PRAGMA" })
        {
            return statement.Skip(1).Take(3).Any(t => t.IsWord && KeyPragmas.Contains(t.Text));
        }

        if (statement.Count == 0 || !statement[0].IsWord || !AccountVerbs.Contains(statement[0].Text))
        {
            return false;
        }

        // CREATE [OR REPLACE | MATERIALIZED | …] LOGIN|USER|ROLE: look a few words ahead.
        return statement.Skip(1).Take(4).Any(t => t.IsWord && AccountObjects.Contains(t.Text));
    }
}
