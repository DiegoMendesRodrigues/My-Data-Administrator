using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Finds destructive commands from the tokens of each statement (ADR-MDA-015): DROP, TRUNCATE, DELETE and UPDATE
/// without WHERE, and ALTER ... DROP. There is no parser, so the heuristic is conservative: a DELETE that joins
/// tables without a WHERE counts as destructive, and a T-SQL statement (where the semicolon is optional) with
/// DROP or TRUNCATE anywhere inside counts too. Dynamic SQL inside strings is not seen.
/// </summary>
internal sealed class StatementRiskAnalyzer(ISqlDialectRegistry dialects) : IStatementRiskAnalyzer
{
    public SqlRiskFacts Analyze(string connectorId, string commandText)
    {
        ArgumentNullException.ThrowIfNull(commandText);
        var profile = SqlLexerProfile.For(dialects.Resolve(connectorId).Id);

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
        if (tokens.Count == 0 || !tokens[0].IsWord)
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
            case "DELETE":
                return HasWhere(tokens) ? None : Destructive(TargetAfter(tokens, IndexOf(tokens, "FROM") + 1, skip: []));
            case "UPDATE":
                return HasWhere(tokens) ? None : Destructive(TargetAfter(tokens, 1, skip: []));
            case "ALTER":
                return tokens.Any(t => t.IsWord && t.Text == "DROP")
                    ? Destructive(TargetAfterObjectWords(tokens, 1))
                    : None;
        }

        if (profile.OptionalTerminator)
        {
            // T-SQL: "SELECT 1 DROP TABLE t" is two statements without a semicolon between them.
            for (var i = 1; i < tokens.Count; i++)
            {
                if (tokens[i] is { IsWord: true, Text: "DROP" or "TRUNCATE" })
                {
                    return Destructive(tokens[i].Text == "TRUNCATE"
                        ? TargetAfter(tokens, i + 1, skip: ["TABLE"])
                        : TargetAfterObjectWords(tokens, i + 1));
                }

                if (tokens[i] is { IsWord: true, Text: "DELETE" or "UPDATE" } && !HasWhere(tokens))
                {
                    return Destructive(null);
                }
            }
        }

        return None;
    }

    private static SqlRiskFacts None { get; } = new(StatementRisk.None, null);

    private static SqlRiskFacts Destructive(string? target) => new(StatementRisk.Destructive, target);

    private static bool HasWhere(IReadOnlyList<SqlToken> tokens) => tokens.Any(t => t.IsWord && t.Text == "WHERE");

    private static int IndexOf(IReadOnlyList<SqlToken> tokens, string word)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].IsWord && tokens[i].Text == word)
            {
                return i;
            }
        }

        return tokens.Count - 1;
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
