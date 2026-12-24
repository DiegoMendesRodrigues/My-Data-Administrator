using System.Text;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Rewrites SQL with the same lexer the splitter uses (no parser, ADR-MDA-008 pending): only words change case and only the
/// white space between tokens changes. A gap with a comment is kept as it is. A text that is not lexically complete, or
/// that the two readings of a backslash split differently, comes back unchanged.
/// </summary>
internal sealed class SqlFormatter : ISqlFormatter
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ALL", "ALTER", "AND", "AS", "ASC", "BETWEEN", "BY", "CASE", "CREATE", "CROSS", "DELETE", "DESC", "DISTINCT", "DROP",
        "ELSE", "END", "EXCEPT", "EXISTS", "FROM", "FULL", "GROUP", "HAVING", "IN", "INNER", "INSERT", "INTERSECT", "INTO",
        "IS", "JOIN", "LEFT", "LIKE", "LIMIT", "NOT", "NULL", "OFFSET", "ON", "OR", "ORDER", "OUTER", "RIGHT", "SELECT",
        "SET", "TABLE", "THEN", "UNION", "UPDATE", "VALUES", "WHEN", "WHERE", "WITH",
    };

    private static readonly HashSet<string> Clauses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "FROM", "WHERE", "GROUP", "ORDER", "HAVING", "LIMIT", "OFFSET", "UNION", "EXCEPT", "INTERSECT", "INSERT",
        "UPDATE", "DELETE", "SET", "VALUES", "LEFT", "RIGHT", "INNER", "FULL", "CROSS", "JOIN",
    };

    public string Apply(string dialectId, string sql, SqlTextTransform transform)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(sql);
        var profile = SqlLexerProfile.For(dialectId);
        var tokens = Read(sql, profile, profile.BackslashAmbiguous);
        if (tokens is null || (profile.BackslashAmbiguous && Read(sql, profile, false) is var other && (other is null || !other.SequenceEqual(tokens))))
        {
            return sql;
        }

        // DELIMITER changes what ends a statement; the text is left to its author.
        if (transform == SqlTextTransform.Format && tokens.Any(t => IsWord(sql, t, "delimiter")))
        {
            return sql;
        }

        var output = new StringBuilder(sql.Length);
        var depth = 0;
        var between = false;
        var copied = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var gap = sql[copied..token.Start];
            var text = sql[token.Start..token.End];
            if (token.Kind == SqlTokenKind.Symbol && text == ")")
            {
                depth = Math.Max(0, depth - 1);
            }

            output.Append(Gap(sql, tokens, i, gap, depth, transform, ref between));
            output.Append(token.Kind != SqlTokenKind.Word
                ? text
                : transform switch
                {
                    SqlTextTransform.Upper => text.ToUpperInvariant(),
                    SqlTextTransform.Lower => text.ToLowerInvariant(),
                    SqlTextTransform.Format when Keywords.Contains(text) => text.ToUpperInvariant(),
                    _ => text,
                });
            if (token.Kind == SqlTokenKind.Symbol && text == "(")
            {
                depth++;
            }

            copied = token.End;
        }

        var tail = sql[copied..];
        output.Append(HasComment(tail) || transform is SqlTextTransform.Upper or SqlTextTransform.Lower ? tail : Spaces(tail, transform, atEnd: true));
        return output.ToString();
    }

    private static string Gap(
        string sql, List<LexToken> tokens, int index, string gap, int depth, SqlTextTransform transform, ref bool between)
    {
        if (HasComment(gap) || transform is SqlTextTransform.Upper or SqlTextTransform.Lower)
        {
            return gap;
        }

        if (transform != SqlTextTransform.Format)
        {
            return Spaces(gap, transform, atEnd: false, atStart: index == 0);
        }

        if (index == 0)
        {
            return string.Empty;
        }

        var previous = tokens[index - 1];
        var token = tokens[index];
        var indent = new string(' ', depth * 4);
        if (previous.Kind == SqlTokenKind.Terminator)
        {
            return "\n\n";
        }

        // GO is a command only on its own line, and strings on two lines may be one string.
        if (IsWord(sql, token, "go") || IsWord(sql, previous, "go") || (previous.Kind == SqlTokenKind.Opaque && token.Kind == SqlTokenKind.Opaque))
        {
            return gap;
        }

        if (token.Kind == SqlTokenKind.Word)
        {
            var word = sql[token.Start..token.End].ToUpperInvariant();
            var before = sql[previous.Start..previous.End].ToUpperInvariant();
            var opensCall = index + 1 < tokens.Count && sql[tokens[index + 1].Start] == '(' && word is "LEFT" or "RIGHT" or "SET" or "VALUES" && before != ")";
            if (word == "BETWEEN")
            {
                between = true;
            }
            else if (word is "AND" or "OR")
            {
                if (between && word == "AND")
                {
                    between = false;
                }
                else
                {
                    return "\n" + indent + "    ";
                }
            }
            else if (Clauses.Contains(word) && !opensCall && before is not ("ON" or "FOR" or "DELETE" or "UNION" or "EXCEPT" or "INTERSECT" or "(")
                && !(word == "JOIN" && before is "LEFT" or "RIGHT" or "INNER" or "FULL" or "CROSS" or "OUTER"))
            {
                return "\n" + indent;
            }
        }

        return gap.Length == 0 ? string.Empty : " ";
    }

    // White space only: keeps the line breaks and treats the spaces of each line.
    private static string Spaces(string gap, SqlTextTransform transform, bool atEnd, bool atStart = false)
    {
        if (gap.Length == 0)
        {
            return gap;
        }

        var lines = gap.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var carriage = lines[i].EndsWith('\r') ? "\r" : string.Empty;
            var line = lines[i][..^carriage.Length];
            var endsLine = i < lines.Length - 1 || atEnd;
            var startsLine = i > 0 || atStart;
            line = transform switch
            {
                SqlTextTransform.TrimStart => startsLine ? string.Empty : line,
                SqlTextTransform.TrimEnd => endsLine ? string.Empty : line,
                _ => startsLine || endsLine || line.Length == 0 ? string.Empty : " ",
            };
            lines[i] = line + carriage;
        }

        return string.Join('\n', lines);
    }

    private static bool HasComment(string gap) =>
        gap.Contains("--", StringComparison.Ordinal) || gap.Contains("/*", StringComparison.Ordinal) || gap.Contains('#') || gap.Contains("*/", StringComparison.Ordinal);

    private static bool IsWord(string sql, LexToken token, string word) =>
        token.Kind == SqlTokenKind.Word && sql.AsSpan(token.Start, token.End - token.Start).Equals(word, StringComparison.OrdinalIgnoreCase);

    private static List<LexToken>? Read(string sql, SqlLexerProfile profile, bool backslashEscapes)
    {
        var lexer = new SqlLexer(sql, profile, backslashEscapes);
        var tokens = new List<LexToken>();
        while (lexer.Next() is { Kind: not SqlTokenKind.End } token)
        {
            tokens.Add(token);
        }

        return lexer.Unterminated ? null : tokens;
    }
}
