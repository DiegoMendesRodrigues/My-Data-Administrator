using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Token-based recognition of a single-table <c>SELECT</c> (ADR-MDA-021); conservative, never guesses.</summary>
internal sealed class SimpleSelectAnalyzer(ISqlDialectRegistry dialects) : ISimpleSelectAnalyzer
{
    private static readonly HashSet<string> AfterTable = ["WHERE", "ORDER", "LIMIT", "OFFSET", "FETCH"];
    private static readonly HashSet<string> Forbidden =
        ["JOIN", "UNION", "INTERSECT", "EXCEPT", "GROUP", "HAVING", "DISTINCT", "INTO", "WITH", "OVER", "TOP", "FOR", "WINDOW", "LATERAL", "AS"];

    public SimpleSelectSource? Analyze(string connectorId, string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var profile = SqlLexerProfile.For(dialects.Resolve(connectorId).Id);
        if (profile.BackslashAmbiguous)
        {
            // MySQL and MariaDB read the text two ways; both readings must agree on a single statement.
            var plain = Scan(sql, profile, backslashEscapes: false);
            var escaped = Scan(sql, profile, backslashEscapes: true);
            return plain is not null && escaped is not null && plain == escaped ? plain : null;
        }

        return Scan(sql, profile, backslashEscapes: false);
    }

    private static SimpleSelectSource? Scan(string sql, SqlLexerProfile profile, bool backslashEscapes)
    {
        var scan = StatementScanner.Scan(sql, profile, backslashEscapes, collectTokens: true);
        if (!scan.IsComplete || scan.Statements.Count != 1)
        {
            return null;
        }

        var tokens = scan.Statements[0].Tokens;
        if (tokens.Count < 4 || tokens[0] is not { IsWord: true, Text: "SELECT" })
        {
            return null;
        }

        var from = -1;
        for (var i = 1; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.IsWord && token.Text == "FROM")
            {
                if (from >= 0)
                {
                    return null;
                }

                from = i;
                continue;
            }

            if (token.IsWord && Forbidden.Contains(token.Text))
            {
                return null;
            }

            // Only words, '*', ',' and '.' before FROM: no functions, parentheses, literals or quoted names.
            if (from < 0 && !(token.IsWord || token.Text is "*" or "," or "."))
            {
                return null;
            }
        }

        if (from < 2 || from + 1 >= tokens.Count || !tokens[from + 1].IsWord)
        {
            return null;
        }

        var parts = new List<string> { tokens[from + 1].Text };
        var next = from + 2;
        while (next + 1 < tokens.Count && tokens[next].Text == "." && tokens[next + 1].IsWord)
        {
            parts.Add(tokens[next + 1].Text);
            next += 2;
        }

        if (parts.Count > 2 || (next < tokens.Count && !(tokens[next].IsWord && AfterTable.Contains(tokens[next].Text))))
        {
            return null;
        }

        return parts.Count == 2 ? new SimpleSelectSource(parts[0], parts[1]) : new SimpleSelectSource(null, parts[0]);
    }
}
