using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Breaks long lines at token boundaries found by the same lexer the splitter uses. A break goes only where the
/// text already has white space between two tokens, or right after a comma or a statement terminator (never
/// part of a longer operator), so a string prefix such as <c>E'..'</c> or an operator such as <c>&lt;=</c>
/// is never torn. Where the dialect reads backslashes in two ways (MySQL, MariaDB), only the boundaries both
/// readings agree on are used.
/// </summary>
internal sealed class SqlLineBreaker : ISqlLineBreaker
{
    public SqlLineBreakResult Break(string dialectId, string sql, int maxLineLength)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLineLength, 20);

        var profile = SqlLexerProfile.For(dialectId);
        var first = Boundaries(sql, profile, backslashEscapes: profile.BackslashAmbiguous);
        if (first is null)
        {
            return Unchanged(sql);
        }

        var points = first;
        if (profile.BackslashAmbiguous)
        {
            var second = Boundaries(sql, profile, backslashEscapes: false);
            if (second is null)
            {
                return Unchanged(sql);
            }

            // Intersect keeps the order of the first list, which is ascending.
            points = [.. first.Intersect(second)];
        }

        var output = new System.Text.StringBuilder(sql.Length + (sql.Length / maxLineLength) + 16);
        var copied = 0;
        var column = 0;
        var breaks = 0;
        foreach (var point in points)
        {
            var segment = sql.AsSpan(copied, point - copied);
            var newline = segment.LastIndexOf('\n');
            column = newline >= 0 ? segment.Length - newline - 1 : column + segment.Length;
            output.Append(segment);
            copied = point;
            if (column >= maxLineLength)
            {
                output.Append('\n');
                column = 0;
                breaks++;
            }
        }

        output.Append(sql.AsSpan(copied));
        var text = breaks == 0 ? sql : output.ToString();
        return new SqlLineBreakResult(text, breaks, LongestLine(text), Complete: true);
    }

    // Offsets where a line break is safe, or null when the text is not lexically complete.
    private static List<int>? Boundaries(string sql, SqlLexerProfile profile, bool backslashEscapes)
    {
        var lexer = new SqlLexer(sql, profile, backslashEscapes);
        var points = new List<int>();
        var previous = default(LexToken);
        var hasPrevious = false;
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == SqlTokenKind.End)
            {
                break;
            }

            if (hasPrevious && IsSafeBreak(sql, previous, token))
            {
                points.Add(previous.End);
            }

            previous = token;
            hasPrevious = true;
        }

        return lexer.Unterminated ? null : points;
    }

    private static bool IsSafeBreak(string sql, LexToken previous, LexToken next)
    {
        var separated = next.Start > previous.End;
        var afterComma = previous.Kind == SqlTokenKind.Terminator || (previous.Kind == SqlTokenKind.Symbol && sql[previous.Start] == ',');
        if (!separated && !afterComma)
        {
            return false;
        }

        // GO (T-SQL) and DELIMITER (MySQL) are commands only when they start a line: never put them there.
        if (next.Kind == SqlTokenKind.Word)
        {
            var word = sql.AsSpan(next.Start, next.End - next.Start);
            if (word.Equals("go", StringComparison.OrdinalIgnoreCase) || word.Equals("delimiter", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static int LongestLine(string text)
    {
        var longest = 0;
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }

            longest = Math.Max(longest, end - start);
            start = end + 1;
        }

        return longest;
    }

    private static SqlLineBreakResult Unchanged(string sql) => new(sql, 0, LongestLine(sql), Complete: false);
}
