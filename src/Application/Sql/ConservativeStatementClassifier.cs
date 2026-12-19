using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Application.Sql;

/// <summary>
/// Dialect-tolerant classifier that errs on the side of "not read-only" (CA-MDA-006). It strips
/// comments, string literals and quoted identifiers, splits the batch on top-level semicolons and
/// classifies each statement by its leading keyword; a batch takes its most restrictive intent.
/// It prevents accidents only: authorization stays with the database server, and dynamic SQL
/// hidden in strings or procedures cannot be seen here.
/// </summary>
internal sealed class ConservativeStatementClassifier : IStatementClassifier
{
    private static readonly HashSet<string> ReadStarts = ["SELECT", "VALUES", "WITH", "SHOW", "DESCRIBE", "DESC", "TABLE"];
    private static readonly HashSet<string> WriteStarts = ["INSERT", "UPDATE", "DELETE", "REPLACE", "MERGE", "UPSERT"];
    private static readonly HashSet<string> SchemaStarts = ["CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME", "COMMENT"];
    private static readonly HashSet<string> TransactionStarts = ["BEGIN", "COMMIT", "END", "ROLLBACK", "SAVEPOINT", "RELEASE", "START"];
    private static readonly HashSet<string> AdministrativeStarts =
    [
        "GRANT", "REVOKE", "ATTACH", "DETACH", "VACUUM", "REINDEX", "ANALYZE", "SET", "USE", "BACKUP", "RESTORE",
        "KILL", "SHUTDOWN", "CALL", "EXEC", "EXECUTE", "DO", "COPY", "LOAD", "LOCK", "CHECKPOINT", "CLUSTER", "REFRESH",
        "DECLARE", "PREPARE", "DEALLOCATE", "LISTEN", "NOTIFY", "IMPORT",
    ];

    /// <summary>Words that make a read-looking statement write (FOR UPDATE, SELECT INTO, CTEs with DML).</summary>
    private static readonly HashSet<string> WriteAnywhere = ["INSERT", "UPDATE", "DELETE", "MERGE", "INTO"];

    /// <summary>SQLite pragmas that only report state when used without an assignment.</summary>
    private static readonly HashSet<string> ReadOnlyPragmas =
    [
        "TABLE_INFO", "TABLE_XINFO", "TABLE_LIST", "INDEX_LIST", "INDEX_INFO", "INDEX_XINFO", "FOREIGN_KEY_LIST",
        "DATABASE_LIST", "COLLATION_LIST", "FUNCTION_LIST", "MODULE_LIST", "PRAGMA_LIST", "COMPILE_OPTIONS",
        "INTEGRITY_CHECK", "QUICK_CHECK", "FOREIGN_KEY_CHECK", "USER_VERSION", "SCHEMA_VERSION", "DATA_VERSION",
        "APPLICATION_ID", "PAGE_COUNT", "PAGE_SIZE", "FREELIST_COUNT", "ENCODING", "FOREIGN_KEYS", "JOURNAL_MODE",
    ];

    public StatementIntent Classify(string connectorId, string commandText)
    {
        ArgumentNullException.ThrowIfNull(commandText);
        if (!SqlTokenizer.TryTokenize(commandText, out var statements) || statements.Count == 0)
        {
            return StatementIntent.Unknown;
        }

        return statements.Select(ClassifyStatement).Max();
    }

    private static StatementIntent ClassifyStatement(IReadOnlyList<SqlToken> tokens)
    {
        var first = tokens[0];
        if (!first.IsWord)
        {
            return StatementIntent.Unknown;
        }

        var keyword = first.Text;
        if (keyword == "EXPLAIN")
        {
            // EXPLAIN ANALYZE runs the statement in some dialects (PostgreSQL, MySQL).
            var rest = tokens.Skip(1).ToArray();
            return rest.Any(t => t.IsWord && t.Text is "ANALYZE" or "ANALYSE")
                ? ClassifyStatement([.. rest.SkipWhile(t => t.IsWord && t.Text is "ANALYZE" or "ANALYSE" or "VERBOSE")])
                : rest.Length > 0 ? StatementIntent.Read : StatementIntent.Unknown;
        }

        if (ReadStarts.Contains(keyword))
        {
            return ContainsWrite(tokens) ? StatementIntent.Write : StatementIntent.Read;
        }

        if (WriteStarts.Contains(keyword))
        {
            return StatementIntent.Write;
        }

        if (SchemaStarts.Contains(keyword))
        {
            return StatementIntent.SchemaChange;
        }

        if (TransactionStarts.Contains(keyword))
        {
            // Transaction control changes nothing by itself; a T-SQL BEGIN ... END block might.
            return ContainsWrite(tokens) || tokens.Any(t => t.IsWord && SchemaStarts.Contains(t.Text))
                ? StatementIntent.Write
                : StatementIntent.Read;
        }

        if (keyword == "PRAGMA")
        {
            return IsReadOnlyPragma(tokens) ? StatementIntent.Read : StatementIntent.Administrative;
        }

        return AdministrativeStarts.Contains(keyword) ? StatementIntent.Administrative : StatementIntent.Unknown;
    }

    private static bool ContainsWrite(IReadOnlyList<SqlToken> tokens)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!token.IsWord)
            {
                continue;
            }

            if (WriteAnywhere.Contains(token.Text))
            {
                return true;
            }

            // REPLACE INTO is DML; replace(...) is a string function.
            if (token.Text == "REPLACE" && i + 1 < tokens.Count && tokens[i + 1] is { IsWord: true, Text: "INTO" })
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsReadOnlyPragma(IReadOnlyList<SqlToken> tokens)
    {
        // PRAGMA [schema.]name [(argument)] — never with "=".
        if (tokens.Any(t => t.Text == "="))
        {
            return false;
        }

        var words = tokens.Skip(1).Where(t => t.IsWord).Select(t => t.Text).ToArray();
        if (words.Length == 0)
        {
            return false;
        }

        var hasSchema = tokens.Count > 3 && tokens[2].Text == ".";
        var name = hasSchema && words.Length > 1 ? words[1] : words[0];
        return ReadOnlyPragmas.Contains(name);
    }
}
