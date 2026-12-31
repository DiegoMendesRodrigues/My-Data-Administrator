using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Dialect-tolerant classifier that errs on the side of "not read-only" (CA-MDA-006). It strips
/// comments, string literals and quoted identifiers, splits the batch on top-level semicolons and
/// classifies each statement by its leading keyword; a batch takes its most restrictive intent.
/// It prevents accidents only: authorization stays with the database server, and dynamic SQL
/// hidden in strings or procedures cannot be seen here.
/// </summary>
internal sealed class ConservativeStatementClassifier(ISqlDialectRegistry dialects) : IStatementClassifier
{
    private static readonly HashSet<string> ReadStarts = ["SELECT", "VALUES", "WITH", "SHOW", "DESCRIBE", "DESC", "TABLE"];
    private static readonly HashSet<string> WriteStarts = ["INSERT", "UPDATE", "DELETE", "REPLACE", "MERGE", "UPSERT"];
    private static readonly HashSet<string> SchemaStarts = ["CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME", "COMMENT", "RECREATE"];
    private static readonly HashSet<string> TransactionStarts = ["BEGIN", "COMMIT", "END", "ROLLBACK", "SAVEPOINT", "RELEASE", "START"];
    private static readonly HashSet<string> AdministrativeStarts =
    [
        "GRANT", "REVOKE", "ATTACH", "DETACH", "VACUUM", "REINDEX", "ANALYZE", "SET", "USE", "BACKUP", "RESTORE",
        "KILL", "SHUTDOWN", "CALL", "EXEC", "EXECUTE", "DO", "COPY", "LOAD", "LOCK", "CHECKPOINT", "CLUSTER", "REFRESH",
        "DECLARE", "PREPARE", "DEALLOCATE", "LISTEN", "NOTIFY", "IMPORT",
    ];

    /// <summary>Words that make a read-looking statement write (FOR UPDATE, SELECT INTO, CTEs with DML).</summary>
    private static readonly HashSet<string> WriteAnywhere = ["INSERT", "UPDATE", "DELETE", "MERGE", "INTO"];

    /// <summary>T-SQL statements that change something and may follow another one without a semicolon.</summary>
    private static readonly HashSet<string> TSqlAdministrative = ["DENY", "DBCC", "RECONFIGURE", "RECEIVE", "REVERT", "WRITETEXT", "UPDATETEXT"];

    /// <summary>The pragmas whose argument in parentheses is a question; in the others <c>PRAGMA name(value)</c> sets the value.</summary>
    private static readonly HashSet<string> QueryArgumentPragmas =
    [
        "TABLE_INFO", "TABLE_XINFO", "TABLE_LIST", "INDEX_LIST", "INDEX_INFO", "INDEX_XINFO", "FOREIGN_KEY_LIST",
        "INTEGRITY_CHECK", "QUICK_CHECK", "FOREIGN_KEY_CHECK",
    ];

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
        var dialect = dialects.Resolve(connectorId).Id;
        if (dialect == SqlDialectIds.MongoDb)
        {
            // Not SQL: the only readable text is the read-only JSON command (ADR-MDA-023); anything else is unknown.
            return DocumentCommand.Parse(commandText).IsSuccess ? StatementIntent.Read : StatementIntent.Unknown;
        }

        if (dialect == SqlDialectIds.Redis)
        {
            // Not SQL: the only readable text is the read-only JSON command (ADR-MDA-024).
            return KeyValueCommand.Parse(commandText).IsSuccess ? StatementIntent.Read : StatementIntent.Unknown;
        }

        var profile = SqlLexerProfile.ForConnection(dialects, connectorId);

        var plain = StatementScanner.Scan(commandText, profile, backslashEscapes: false, collectTokens: true);
        if (!profile.BackslashAmbiguous || !commandText.Contains('\\', StringComparison.Ordinal))
        {
            return ClassifyReading(plain, profile);
        }

        // The server decides whether a backslash escapes (NO_BACKSLASH_ESCAPES): read the text both ways and
        // keep the more restrictive result. If the two readings do not see the same statements, the text
        // is hiding something from one of them and counts as unknown.
        var escaped = StatementScanner.Scan(commandText, profile, backslashEscapes: true, collectTokens: true);
        return SameStatements(plain, escaped)
            ? (StatementIntent)Math.Max((int)ClassifyReading(plain, profile), (int)ClassifyReading(escaped, profile))
            : StatementIntent.Unknown;
    }

    private static bool SameStatements(ScanResult plain, ScanResult escaped)
    {
        if (plain.IsComplete != escaped.IsComplete || plain.Statements.Count != escaped.Statements.Count)
        {
            return false;
        }

        for (var i = 0; i < plain.Statements.Count; i++)
        {
            if (!plain.Statements[i].Tokens.SequenceEqual(escaped.Statements[i].Tokens))
            {
                return false;
            }
        }

        return true;
    }

    private static StatementIntent ClassifyReading(ScanResult scan, SqlLexerProfile profile)
    {
        if (!scan.IsComplete || scan.Statements.Count == 0)
        {
            return StatementIntent.Unknown;
        }

        return scan.Statements.Select(s => ClassifyVersioned(profile, s.Tokens)).Max();
    }

    /// <summary>
    /// <c>/*!99999 EXPLAIN */ DELETE ...</c>: a server older than the version skips the word that makes the statement a read, so a
    /// statement that starts inside such a comment is never one.
    /// </summary>
    private static StatementIntent ClassifyVersioned(SqlLexerProfile profile, IReadOnlyList<SqlToken> tokens)
    {
        var intent = ClassifyStatement(profile, tokens);
        return intent == StatementIntent.Read && tokens[0].MayBeSkipped ? StatementIntent.Unknown : intent;
    }

    private static StatementIntent ClassifyStatement(SqlLexerProfile profile, IReadOnlyList<SqlToken> tokens)
    {
        var first = tokens[0];
        if (!first.IsWord)
        {
            return StatementIntent.Unknown;
        }

        var keyword = first.Text;
        if (keyword == "EXPLAIN")
        {
            if (profile.OptionalTerminator)
            {
                // T-SQL has no EXPLAIN: the word is taken as the call of a procedure that does not exist, and what follows runs.
                return StrongestInside(tokens);
            }

            if (profile.SlashTerminator && tokens.TakeWhile(t => t is not { IsWord: true, Text: "FOR" }).Any(t => t is { IsWord: true, Text: "INTO" }))
            {
                // EXPLAIN PLAN INTO t FOR ...: Oracle writes the plan in the table that is named.
                return StatementIntent.Write;
            }

            // EXPLAIN ANALYZE runs the statement in some dialects (PostgreSQL, MySQL).
            var rest = tokens.Skip(1).ToArray();
            if (rest.Length > 0 && rest[0].Text == "(" && rest.TakeWhile(t => t.Text != ")").Any(t => t is { IsWord: false, Text: "?" }))
            {
                // EXPLAIN ("analyze") ...: a quoted option cannot be read here.
                return StatementIntent.Unknown;
            }

            return rest.Any(t => t.IsWord && t.Text is "ANALYZE" or "ANALYSE")
                ? ClassifyStatement(profile, [.. rest.SkipWhile(t => t.IsWord && t.Text is "ANALYZE" or "ANALYSE" or "VERBOSE")])
                : rest.Length > 0 ? StatementIntent.Read : StatementIntent.Unknown;
        }

        if (ReadStarts.Contains(keyword) || profile.ExtraReadStarts.Contains(keyword))
        {
            var found = profile.OptionalTerminator
                ? StrongestInside(tokens)
                : ContainsWrite(tokens) || MovesSequence(tokens) ? StatementIntent.Write : StatementIntent.Read;
            return found < StatementIntent.Administrative && CallsSideEffectFunction(profile, tokens) ? StatementIntent.Administrative : found;
        }

        if (WriteStarts.Contains(keyword))
        {
            return StatementIntent.Write;
        }

        if (SchemaStarts.Contains(keyword))
        {
            return StatementIntent.SchemaChange;
        }

        if (profile.SlashTerminator && keyword == "BEGIN")
        {
            // A PL/SQL block runs procedures that the lexer cannot see into.
            return StatementIntent.Administrative;
        }

        if (TransactionStarts.Contains(keyword))
        {
            if (tokens.Zip(tokens.Skip(1)).Any(p => p.First is { IsWord: true, Text: "READ" } && p.Second is { IsWord: true, Text: "WRITE" }))
            {
                // BEGIN READ WRITE lifts the read-only mode the server keeps for the session.
                return StatementIntent.Administrative;
            }

            if (profile.OptionalTerminator)
            {
                // A T-SQL BEGIN ... END block, or COMMIT EXEC p: the statements inside count.
                return StrongestInside(tokens);
            }

            // Transaction control changes nothing by itself.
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

    /// <summary>
    /// T-SQL: the semicolon is optional, so <c>SELECT 1 DROP TABLE t</c> is two statements. Any word that starts
    /// a statement that is not a read raises the intent of the one it appears in.
    /// </summary>
    private static StatementIntent StrongestInside(IReadOnlyList<SqlToken> tokens)
    {
        var intent = ContainsWrite(tokens) || MovesSequence(tokens) ? StatementIntent.Write : StatementIntent.Read;
        for (var i = 1; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (!token.IsWord)
            {
                continue;
            }

            if (SchemaStarts.Contains(token.Text))
            {
                intent = (StatementIntent)Math.Max((int)intent, (int)StatementIntent.SchemaChange);
            }
            else if ((AdministrativeStarts.Contains(token.Text) && token.Text is not ("SET" or "USE" or "DO" or "LOAD" or "LOCK" or "COPY" or "IMPORT"))
                || TSqlAdministrative.Contains(token.Text)
                || (token.Text is "ENABLE" or "DISABLE" && i + 1 < tokens.Count && tokens[i + 1] is { IsWord: true, Text: "TRIGGER" }))
            {
                intent = (StatementIntent)Math.Max((int)intent, (int)StatementIntent.Administrative);
            }
        }

        return intent;
    }

    private static bool CallsSideEffectFunction(SqlLexerProfile profile, IReadOnlyList<SqlToken> tokens)
    {
        if (profile.SideEffectFunctions.Count == 0)
        {
            return false;
        }

        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            var name = tokens[i].QuotedName ?? (tokens[i].IsWord ? tokens[i].Text : null);
            if (name is null)
            {
                continue;
            }

            if (tokens[i + 1].Text == "(" && profile.SideEffectFunctions.Contains(name))
            {
                // OPENROWSET(BULK ...) reads a file; the other forms send a text to another server.
                if (name != "OPENROWSET" || i + 2 >= tokens.Count || tokens[i + 2] is not { IsWord: true, Text: "BULK" })
                {
                    return true;
                }
            }

            // U&"\0073et_config"(...): the escapes hide the name of the function.
            if (tokens[i].QuotedName is not null && i >= 2 && tokens[i - 1].Text == "&" && tokens[i - 2] is { IsWord: true, Text: "U" }
                && (tokens[i + 1] is { IsWord: true, Text: "UESCAPE" } || (tokens[i + 1].Text == "(" && name.Contains('\\', StringComparison.Ordinal))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <c>NEXT VALUE FOR s</c>, <c>s.NEXTVAL</c>, <c>NEXTVAL(s)</c>, <c>NEXTVAL FOR s</c> and Firebird's <c>GEN_ID(s, n)</c> move a sequence,
    /// and no rollback brings the number back (ADR-MDA-011).
    /// </summary>
    private static bool MovesSequence(IReadOnlyList<SqlToken> tokens)
    {
        for (var i = 1; i < tokens.Count; i++)
        {
            if (!tokens[i].IsWord)
            {
                continue;
            }

            string At(int index) => index < tokens.Count ? tokens[index].Text : string.Empty;
            switch (tokens[i].Text)
            {
                case "NEXT" when At(i + 1) == "VALUE" && At(i + 2) == "FOR":
                case "NEXTVAL" when tokens[i - 1].Text == "." || At(i + 1) is "(" or "FOR":
                // GEN_ID(s, 0) only reads the current number.
                case "GEN_ID" when At(i + 1) == "(" && !(At(i + 3) == "," && At(i + 4) == "0" && At(i + 5) == ")"):
                    return true;
            }
        }

        return false;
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
        // PRAGMA [schema.]name [(argument)] — never with "=", and the argument only where it is a question.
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
        return ReadOnlyPragmas.Contains(name) && (QueryArgumentPragmas.Contains(name) || tokens.All(t => t.Text != "("));
    }
}
