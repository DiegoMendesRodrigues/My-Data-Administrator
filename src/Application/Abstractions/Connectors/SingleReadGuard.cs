namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Read-only by construction for connectors whose command is query text (ADR-MDA-035 and 036): the only text sent is one statement that
/// starts with an allowed word (<c>SELECT</c>). This is a lexical check (comments, quotes, backticks and <c>$$</c> strings are skipped),
/// not a parser; the privileges of the user remain the final authority.
/// </summary>
public static class SingleReadGuard
{
    /// <summary>Whether the text is exactly one statement whose first word is one of <paramref name="allowedFirstWords"/> (a trailing semicolon is allowed).</summary>
    /// <param name="text">The command text.</param>
    /// <param name="allowedFirstWords">Words that may start the statement, compared without regard to case.</param>
    public static bool IsSingleRead(string text, params string[] allowedFirstWords)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(allowedFirstWords);
        var i = 0;
        var sawWord = false;
        var first = string.Empty;
        var ended = false;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '-' && Next(text, i) == '-' || c == '/' && Next(text, i) == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && Next(text, i) == '*')
            {
                var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    return false;
                }

                i = close + 2;
            }
            else if (ended)
            {
                return false;
            }
            else if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(text, i, c);
                if (i < 0)
                {
                    return false;
                }
            }
            else if (c == '$' && Next(text, i) == '$')
            {
                var close = text.IndexOf("$$", i + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    return false;
                }

                i = close + 2;
            }
            else if (c == ';')
            {
                ended = true;
                i++;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                if (!sawWord)
                {
                    sawWord = true;
                    first = text[start..i];
                }
            }
            else
            {
                i++;
            }
        }

        return sawWord && allowedFirstWords.Contains(first, StringComparer.OrdinalIgnoreCase);
    }

    private static char Next(string text, int i) => i + 1 < text.Length ? text[i + 1] : '\0';

    private static int SkipQuoted(string text, int start, char quote)
    {
        var i = start + 1;
        while (i < text.Length)
        {
            if (text[i] == quote)
            {
                if (Next(text, i) == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return -1;
    }
}
