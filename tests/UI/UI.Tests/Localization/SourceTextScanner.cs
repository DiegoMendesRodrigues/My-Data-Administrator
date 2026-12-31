using System.Text;
using System.Text.RegularExpressions;

namespace MyDataAdministrator.UI.Tests.Localization;

/// <summary>
/// Finds in the sources of the inner layers the English texts that reach the screen (ADR-MDA-107). Each one is a key of
/// the message catalog; an interpolation hole becomes <c>{0}</c>, <c>{1}</c> and so on.
/// </summary>
internal static partial class SourceTextScanner
{
    // Command previews and the prompt sent to the AI: they look like messages and are not read as interface text.
    private static readonly HashSet<string> NotUserText = new(StringComparer.Ordinal)
    {
        "{0}\nInterface language: {1}.\nSQL dialect: {2}.\nTask: {3}",
        "{0} role {1}: {2}",
        "{0} {1}/_security {2}.{3}: {4}",
    };

    public static SortedSet<string> Scan(string sourceRoot)
    {
        var texts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            var parts = Path.GetRelativePath(sourceRoot, path).Split(Path.DirectorySeparatorChar);
            if (parts[0] == "Presentation" || parts.Any(p => p is "bin" or "obj" or "Migrations"))
            {
                continue;
            }

            foreach (var (text, before) in Literals(File.ReadAllText(path)))
            {
                if (IsUserText(text, before) && !NotUserText.Contains(text))
                {
                    texts.Add(text);
                }
            }
        }

        return texts;
    }

    /// <summary>The literals of a file, concatenations joined, each with the code that precedes it in its statement.</summary>
    internal static IEnumerable<(string Text, string Before)> Literals(string code)
    {
        var found = new List<(string, string)>();
        var statement = new StringBuilder();
        var i = 0;
        while (i < code.Length)
        {
            var c = code[i];
            if (c == '/' && Next(code, i) == '/')
            {
                while (i < code.Length && code[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && Next(code, i) == '*')
            {
                var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? code.Length : end + 2;
            }
            else if (c == '\'')
            {
                var end = i + 1;
                while (end < code.Length && code[end] != '\'')
                {
                    end += code[end] == '\\' ? 2 : 1;
                }

                i = end + 1;
                statement.Append("' '");
            }
            else if (Opens(code, i))
            {
                var text = new StringBuilder();
                var holes = 0;
                while (true)
                {
                    i = Read(code, i, text, ref holes);
                    var next = SkipSpace(code, i);
                    if (next < code.Length && code[next] == '+')
                    {
                        var after = SkipSpace(code, next + 1);
                        if (after < code.Length && Opens(code, after))
                        {
                            i = after;
                            continue;
                        }
                    }

                    break;
                }

                found.Add((text.ToString(), statement.ToString()));
                statement.Append("\"\"");
            }
            else
            {
                if (c is ';' or '{' or '}')
                {
                    statement.Clear();
                }
                else
                {
                    statement.Append(c);
                }

                i++;
            }
        }

        return found;
    }

    private static char Next(string code, int i) => i + 1 < code.Length ? code[i + 1] : '\0';

    private static int SkipSpace(string code, int i)
    {
        while (i < code.Length && char.IsWhiteSpace(code[i]))
        {
            i++;
        }

        return i;
    }

    private static bool Opens(string code, int i)
    {
        while (i < code.Length && code[i] is '$' or '@')
        {
            i++;
        }

        return i < code.Length && code[i] == '"';
    }

    private static int Read(string code, int i, StringBuilder text, ref int holes)
    {
        var dollars = 0;
        var verbatim = false;
        for (; code[i] is '$' or '@'; i++)
        {
            dollars += code[i] == '$' ? 1 : 0;
            verbatim |= code[i] == '@';
        }

        var quotes = 0;
        while (i + quotes < code.Length && code[i + quotes] == '"')
        {
            quotes++;
        }

        if (quotes >= 3)
        {
            // Raw literals hold SQL, scripts and JSON, never a message.
            var close = code.IndexOf(new string('"', quotes), i + quotes, StringComparison.Ordinal);
            return close < 0 ? code.Length : close + quotes;
        }

        for (i++; i < code.Length; i++)
        {
            var c = code[i];
            if (c == '"')
            {
                if (verbatim && Next(code, i) == '"')
                {
                    text.Append('"');
                    i++;
                    continue;
                }

                return i + 1;
            }

            if (c == '\\' && !verbatim)
            {
                var escaped = code[++i];
                text.Append(escaped switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => escaped });
            }
            else if (dollars > 0 && c is '{' or '}' && Next(code, i) == c)
            {
                text.Append(c);
                i++;
            }
            else if (dollars > 0 && c == '{')
            {
                var depth = 1;
                for (i++; i < code.Length; i++)
                {
                    if (Opens(code, i))
                    {
                        var inner = 0;
                        i = Read(code, i, new StringBuilder(), ref inner) - 1;
                    }
                    else if (code[i] == '\'')
                    {
                        // A character, which may be a quote or a brace: 'x' or '\x'.
                        i = code.IndexOf('\'', i + (code[i + 1] == '\\' ? 3 : 2));
                    }
                    else if (code[i] == '{')
                    {
                        depth++;
                    }
                    else if (code[i] == '}' && --depth == 0)
                    {
                        break;
                    }
                }

                text.Append('{').Append(holes++).Append('}');
            }
            else
            {
                text.Append(c);
            }
        }

        return i;
    }

    private static bool IsUserText(string text, string before)
    {
        var bare = Hole().Replace(text, string.Empty);
        if (!bare.Contains(' ', StringComparison.Ordinal) || bare.Count(char.IsLetter) < 4 || NotProse().IsMatch(before))
        {
            return false;
        }

        // A message is a sentence, or ends by carrying what something else said; a log template names its holes.
        var end = text.TrimEnd();
        return end.Length > 0 && (end[^1] is '.' or '?' or '!' || Carries().IsMatch(end)) && !LogTemplate().IsMatch(text)
            && !Sql().IsMatch(text.TrimStart()) && !Pattern().IsMatch(text);
    }

    // Regular expressions of the code are not text.
    [GeneratedRegex(@"\(\?|^::|^\^|^\\b")]
    private static partial Regex Pattern();

    [GeneratedRegex(@": \{\d+\}$")]
    private static partial Regex Carries();

    [GeneratedRegex(@"\{[A-Z][A-Za-z]+[}:]")]
    private static partial Regex LogTemplate();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Hole();

    // Logs, exceptions (never shown: the screen gets an Error) and attributes.
    [GeneratedRegex(@"\b(Log\.|[Ll]ogger\??\.|_log\.|Log[A-Z]\w*\(|Exception\(|Debug\.|Trace\.|\[LoggerMessage|\[Obsolete|\[SuppressMessage)")]
    private static partial Regex NotProse();

    [GeneratedRegex(@"^(SELECT|MERGE|--)\b")]
    private static partial Regex Sql();
}
