using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Finds destructive commands from the tokens of each statement (ADR-MDA-015): DROP, TRUNCATE, DELETE and UPDATE
/// without WHERE, ALTER ... DROP, ALTER ... TRUNCATE PARTITION and the CREATE that replaces a table or a database. There is no parser, so the heuristic is conservative: a DELETE that joins
/// tables without a WHERE of its own counts as destructive, and a T-SQL statement (where the semicolon is optional)
/// with DROP or TRUNCATE anywhere inside counts too. Dynamic SQL inside strings is not seen.
/// </summary>
internal sealed class StatementRiskAnalyzer(ISqlDialectRegistry dialects) : IStatementRiskAnalyzer
{
    public SqlRiskFacts Analyze(string connectorId, string commandText)
    {
        ArgumentNullException.ThrowIfNull(commandText);
        var profile = SqlLexerProfile.ForConnection(dialects, connectorId);

        var plain = AnalyzeReading(commandText, profile, backslashEscapes: false);
        if (!profile.BackslashAmbiguous)
        {
            return plain;
        }

        // The server decides whether a backslash escapes: read it both ways and keep the worse finding.
        var escaped = AnalyzeReading(commandText, profile, backslashEscapes: true);
        return escaped.Risk > plain.Risk ? escaped : plain;
    }

    private static SqlRiskFacts AnalyzeReading(string sql, SqlLexerProfile profile, bool backslashEscapes)
    {
        var scan = StatementScanner.Scan(sql, profile, backslashEscapes, collectTokens: true);
        var worst = new SqlRiskFacts(StatementRisk.None, null);
        foreach (var statement in scan.Statements)
        {
            var found = AnalyzeStatement(profile, statement.Tokens);
            if (found.Risk > worst.Risk || (found.Risk == worst.Risk && worst.Target is null && found.Target is not null))
            {
                worst = found;
            }
        }

        return worst;
    }

    private static SqlRiskFacts AnalyzeStatement(SqlLexerProfile profile, IReadOnlyList<SqlToken> tokens)
    {
        if (tokens.Count > 0 && tokens[0].MayBeSkipped)
        {
            // The server may skip the first word (/*!99999 SELECT */ DROP TABLE t): any other one may be where the statement starts.
            profile = profile with { OptionalTerminator = true };
        }
        else if (tokens.Count == 0 || !tokens[0].IsWord)
        {
            return new SqlRiskFacts(StatementRisk.None, null);
        }

        var keyword = tokens[0].Text;
        switch (keyword)
        {
            case "DROP":
                return Destructive(TargetAfterObjectWords(tokens, 1));
            case "TRUNCATE":
                return Destructive(TargetAfter(tokens, 1, skip: ["TABLE"]));
            case "ALTER" when tokens.Any(t => t.IsWord && t.Text is "DROP" or "TRUNCATE"):
                return Destructive(TargetAfterObjectWords(tokens, 1));
            case "CREATE" or "RECREATE" when ReplacedObject(tokens) is { } name:
                // CREATE OR REPLACE TABLE (MariaDB, DuckDB) and RECREATE TABLE (Firebird) drop the table and its rows first.
                return Destructive(TargetAfterObjectWords(tokens, name));
            case "ALTER" or "CREATE" or "RECREATE" when !profile.OptionalTerminator:
                // The body of a routine or trigger is only stored, not run.
                return None;
        }

        // DELETE and UPDATE may also come after WITH, EXPLAIN ANALYZE or BEGIN, and in T-SQL (where the semicolon is optional) after
        // any other statement, like "SELECT 1 DROP TABLE t".
        for (var i = 0; i < tokens.Count; i++)
        {
            if (profile.OptionalTerminator && tokens[i] is { IsWord: true, Text: "DROP" or "TRUNCATE" })
            {
                return Destructive(tokens[i].Text == "TRUNCATE"
                    ? TargetAfter(tokens, i + 1, skip: ["TABLE"])
                    : TargetAfterObjectWords(tokens, i + 1));
            }

            if (StartsRowChange(tokens, i) && !HasWhere(tokens, i, out var from))
            {
                return Destructive(TargetAfter(tokens, from + 1, skip: []));
            }
        }

        return None;
    }

    /// <summary>The position after <c>CREATE OR REPLACE</c> or <c>RECREATE</c>, when what is replaced holds data.</summary>
    private static int? ReplacedObject(IReadOnlyList<SqlToken> tokens)
    {
        var at = tokens[0].Text == "RECREATE" ? 1 : tokens.Count > 3 && tokens[1].Text == "OR" && tokens[2].Text == "REPLACE" ? 3 : 0;
        var kind = tokens.Skip(at).Take(3).FirstOrDefault(t => t.Text is not ("TEMP" or "TEMPORARY" or "GLOBAL"));
        return at > 0 && kind is { IsWord: true, Text: "TABLE" or "DATABASE" or "SCHEMA" } ? at : null;
    }

    private static SqlRiskFacts None { get; } = new(StatementRisk.None, null);

    private static SqlRiskFacts Destructive(string? target) => new(StatementRisk.Destructive, target);

    /// <summary>Whether a DELETE or UPDATE statement starts here, and not <c>ON DELETE CASCADE</c>, <c>FOR UPDATE</c>, <c>THEN DELETE</c> or a privilege.</summary>
    private static bool StartsRowChange(IReadOnlyList<SqlToken> tokens, int index)
    {
        if (tokens[index] is not { IsWord: true, Text: "DELETE" or "UPDATE" })
        {
            return false;
        }

        if (index == 0)
        {
            return true;
        }

        if (index + 1 >= tokens.Count || tokens[index - 1].Text is "FOR" or "KEY" or "AFTER" or "BEFORE" or "." or ",")
        {
            return false;
        }

        var next = tokens[index + 1];
        return next.IsWord
            ? next.Text is not ("ON" or "AS" or "SET" or "NO" or "CASCADE" or "RESTRICT" or "WHEN" or "WHERE" or "OUTPUT" or "TO")
            : next.Text is "?" or "#" or "@";
    }

    /// <summary>
    /// Whether the statement that starts at <paramref name="index"/> has its own WHERE: one inside a subquery, or of the next statement
    /// of the text, does not limit the rows. <paramref name="from"/> is the token before the table name.
    /// </summary>
    private static bool HasWhere(IReadOnlyList<SqlToken> tokens, int index, out int from)
    {
        from = index;
        var delete = tokens[index].Text == "DELETE";
        var depth = 0;
        var cases = 0;
        for (var i = index + 1; i < tokens.Count && depth >= 0; i++)
        {
            var token = tokens[i];
            if (!token.IsWord)
            {
                depth += token.Text == "(" ? 1 : token.Text == ")" ? -1 : 0;
                if (depth == 0 && token.Text == ";")
                {
                    return false;
                }
            }
            else if (depth == 0)
            {
                if (token.Text == "WHERE")
                {
                    // Inside /*!99999 ... */ it limits nothing on a server that skips it.
                    if (token.MayBeSkipped)
                    {
                        continue;
                    }

                    return true;
                }

                if (token.Text == "CASE")
                {
                    cases++;
                }
                else if (token.Text == "END" && cases-- == 0)
                {
                    return false;
                }

                if (token.Text is "SELECT" or "INSERT" or "DELETE" or "UPDATE" or "MERGE" or "EXEC" or "EXECUTE" or "DROP" or "TRUNCATE")
                {
                    return false;
                }

                if (delete && from == index && token.Text == "FROM")
                {
                    from = i;
                }
            }
        }

        return false;
    }

    /// <summary>DROP TABLE [IF EXISTS] name, ALTER TABLE name ...: skips the object kind words, then reads the name.</summary>
    private static string? TargetAfterObjectWords(IReadOnlyList<SqlToken> tokens, int from) =>
        TargetAfter(tokens, from, skip: ["TABLE", "VIEW", "INDEX", "DATABASE", "SCHEMA", "TRIGGER", "PROCEDURE", "FUNCTION", "SEQUENCE", "TYPE", "IF", "EXISTS", "MATERIALIZED", "TEMPORARY", "TEMP", "UNIQUE", "CONCURRENTLY", "ONLY"]);

    /// <summary>Reads a possibly qualified name (a.b.c) starting at <paramref name="from"/>, after the words in <paramref name="skip"/>.</summary>
    private static string? TargetAfter(IReadOnlyList<SqlToken> tokens, int from, string[] skip)
    {
        var i = from;
        while (i < tokens.Count && tokens[i].IsWord && skip.Contains(tokens[i].Text))
        {
            i++;
        }

        if (i >= tokens.Count || !tokens[i].IsWord)
        {
            return null;
        }

        var name = tokens[i].Text;
        while (i + 2 < tokens.Count && tokens[i + 1].Text == "." && tokens[i + 2].IsWord)
        {
            name += "." + tokens[i + 2].Text;
            i += 2;
        }

        return name;
    }
}
