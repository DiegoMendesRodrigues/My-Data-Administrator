namespace MyDataAdministrator.Application.Sql;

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
internal static class CredentialStatementDetector
{
    private static readonly string[] RawMarkers = ["PASSWORD", "PASSWD", "PWD", "SECRET", "CREDENTIAL", "IDENTIFIED"];

    private static readonly HashSet<string> AccountObjects = new(StringComparer.Ordinal) { "LOGIN", "USER", "ROLE" };

    private static readonly HashSet<string> AccountVerbs = new(StringComparer.Ordinal) { "CREATE", "ALTER" };

    /// <summary>Whether the command may carry credentials.</summary>
    public static bool MayContainCredentials(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        foreach (var marker in RawMarkers)
        {
            if (sql.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!SqlTokenizer.TryTokenize(sql, out var statements))
        {
            return true;
        }

        return statements.Any(ManagesAccounts);
    }

    private static bool ManagesAccounts(List<SqlToken> statement)
    {
        if (statement.Count == 0 || !statement[0].IsWord || !AccountVerbs.Contains(statement[0].Text))
        {
            return false;
        }

        // CREATE [OR REPLACE | MATERIALIZED | …] LOGIN|USER|ROLE: look a few words ahead.
        return statement.Skip(1).Take(4).Any(t => t.IsWord && AccountObjects.Contains(t.Text));
    }
}
