using System.Text;

namespace MyDataAdministrator.Application.Sql;

/// <summary>A word (upper-cased keyword or identifier) or a single symbol.</summary>
internal readonly record struct SqlToken(string Text, bool IsWord);

/// <summary>
/// Minimal SQL lexer for classification: drops comments, string literals, quoted identifiers and
/// dollar-quoted bodies, and splits statements on top-level semicolons.
/// </summary>
internal static class SqlTokenizer
{
    /// <returns>False when a comment, literal or quoted identifier is not terminated.</returns>
    public static bool TryTokenize(string sql, out List<List<SqlToken>> statements)
    {
        statements = [];
        var current = new List<SqlToken>();
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '-' && Peek(sql, i + 1) == '-')
            {
                var end = sql.IndexOf('\n', i);
                i = end < 0 ? sql.Length : end + 1;
            }
            else if (c == '/' && Peek(sql, i + 1) == '*')
            {
                var end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    return false;
                }

                i = end + 2;
            }
            else if (c is '\'' or '"' or '`')
            {
                if (!SkipQuoted(sql, ref i, c))
                {
                    return false;
                }

                // Literals and quoted identifiers become an opaque placeholder.
                current.Add(new SqlToken("?", IsWord: false));
            }
            else if (c == '[')
            {
                var end = sql.IndexOf(']', i + 1);
                if (end < 0)
                {
                    return false;
                }

                i = end + 1;
                current.Add(new SqlToken("?", IsWord: false));
            }
            else if (c == '$' && TryDollarTag(sql, i, out var tag))
            {
                var end = sql.IndexOf(tag, i + tag.Length, StringComparison.Ordinal);
                if (end < 0)
                {
                    return false;
                }

                i = end + tag.Length;
                current.Add(new SqlToken("?", IsWord: false));
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] is '_' or '$'))
                {
                    i++;
                }

                current.Add(new SqlToken(sql[start..i].ToUpperInvariant(), IsWord: true));
            }
            else if (c == ';')
            {
                Flush(statements, ref current);
                i++;
            }
            else
            {
                current.Add(new SqlToken(c.ToString(), IsWord: false));
                i++;
            }
        }

        Flush(statements, ref current);
        return true;
    }

    private static void Flush(List<List<SqlToken>> statements, ref List<SqlToken> current)
    {
        if (current.Count > 0)
        {
            statements.Add(current);
            current = [];
        }
    }

    private static char Peek(string sql, int index) => index < sql.Length ? sql[index] : '\0';

    /// <summary>Skips a quoted run where a doubled quote escapes itself.</summary>
    private static bool SkipQuoted(string sql, ref int i, char quote)
    {
        i++;
        while (i < sql.Length)
        {
            if (sql[i] == quote)
            {
                if (Peek(sql, i + 1) == quote)
                {
                    i += 2;
                    continue;
                }

                i++;
                return true;
            }

            // MySQL-style backslash escapes inside single-quoted strings.
            i += sql[i] == '\\' && quote == '\'' ? 2 : 1;
        }

        return false;
    }

    /// <summary>PostgreSQL dollar quoting: <c>$$</c> or <c>$tag$</c>.</summary>
    private static bool TryDollarTag(string sql, int i, out string tag)
    {
        var builder = new StringBuilder("$");
        var j = i + 1;
        while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] == '_'))
        {
            builder.Append(sql[j]);
            j++;
        }

        if (j < sql.Length && sql[j] == '$' && (builder.Length == 1 || !char.IsDigit(builder[1])))
        {
            tag = builder.Append('$').ToString();
            return true;
        }

        tag = string.Empty;
        return false;
    }
}
