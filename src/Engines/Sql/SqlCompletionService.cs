using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Completion by lexical context only (RF-MDA-021).</summary>
internal sealed class SqlCompletionService : ISqlCompletionService
{
    /// <summary>How much text before the caret is read; completion must stay fast in large scripts.</summary>
    internal const int WindowLength = 8 * 1024;

    private static readonly HashSet<string> TableWords = new(StringComparer.OrdinalIgnoreCase) { "FROM", "JOIN", "INTO", "UPDATE", "TABLE" };

    public SqlCompletionContext Analyze(string dialectId, string text, int caret)
    {
        ArgumentNullException.ThrowIfNull(text);
        caret = Math.Clamp(caret, 0, text.Length);
        var profile = SqlLexerProfile.For(dialectId);

        var windowStart = Math.Max(0, caret - WindowLength);
        var before = text.Substring(windowStart, caret - windowStart);

        var prefixStart = before.Length;
        while (prefixStart > 0 && IsWordChar(before[prefixStart - 1]))
        {
            prefixStart--;
        }

        var none = new SqlCompletionContext(false, caret, 0, null, false);
        var lexer = new SqlLexer(before, profile, backslashEscapes: profile.BackslashAmbiguous);
        string? previousWord = null;
        var lastEnd = 0;
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == SqlTokenKind.End)
            {
                break;
            }

            lastEnd = token.End;
            if (token.Kind == SqlTokenKind.Word && token.End <= prefixStart)
            {
                previousWord = before.Substring(token.Start, token.End - token.Start);
            }
            else if (token.End <= prefixStart)
            {
                previousWord = null;
            }
        }

        // An open string, quoted identifier or block comment at the caret, or a line comment on its line.
        if (lexer.Unterminated || InLineComment(before, lastEnd, profile))
        {
            return none;
        }

        string? qualifier = null;
        if (prefixStart > 0 && before[prefixStart - 1] == '.')
        {
            qualifier = ReadQualifier(before, prefixStart - 1);
            if (qualifier is null)
            {
                return none;
            }
        }

        var expectsTable = qualifier is null && previousWord is not null && TableWords.Contains(previousWord);
        return new SqlCompletionContext(true, windowStart + prefixStart, before.Length - prefixStart, qualifier, expectsTable);
    }

    public IReadOnlyList<SqlCompletionItem> Complete(
        string dialectId, string text, SqlCompletionContext context, IReadOnlyCollection<SqlKnownObject> known, int limit = 200)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(context);
        if (!context.CanComplete || limit <= 0)
        {
            return [];
        }

        var prefix = text.Substring(Math.Min(context.ReplaceStart, text.Length), Math.Min(context.ReplaceLength, Math.Max(0, text.Length - context.ReplaceStart)));
        var lower = prefix.Length > 0 && prefix.All(c => !char.IsUpper(c));

        if (context.Qualifier is { } qualifier)
        {
            return [.. known
                .Where(k => string.Equals(k.Qualifier, qualifier, StringComparison.OrdinalIgnoreCase) && Matches(k.Name, prefix))
                .OrderBy(k => k.Kind == SqlCompletionKind.Column ? 0 : 1)
                .ThenBy(k => k.Name, StringComparer.OrdinalIgnoreCase)
                .Take(limit)
                .Select(k => ToItem(dialectId, k))];
        }

        var objects = known
            .Where(k => Matches(k.Name, prefix))
            .Select(k => (Item: ToItem(dialectId, k), Rank: context.ExpectsTable ? TableRank(k.Kind) : 2 + KindRank(k.Kind)));
        var keywords = SqlKeywords.For(dialectId)
            .Where(k => Matches(k, prefix))
            .Select(k => (Item: new SqlCompletionItem(lower ? k.ToLowerInvariant() : k, lower ? k.ToLowerInvariant() : k, SqlCompletionKind.Keyword, null), Rank: context.ExpectsTable ? 5 : 1));

        return [.. objects.Concat(keywords)
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Item.Label.StartsWith(prefix, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Item.Label, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(x => x.Item)];
    }

    private static int TableRank(SqlCompletionKind kind) => kind switch
    {
        SqlCompletionKind.Table or SqlCompletionKind.View => 0,
        SqlCompletionKind.Schema => 1,
        _ => 6,
    };

    private static int KindRank(SqlCompletionKind kind) => kind switch
    {
        SqlCompletionKind.Table or SqlCompletionKind.View => 0,
        SqlCompletionKind.Column => 1,
        _ => 2,
    };

    private static bool Matches(string name, string prefix) => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    private static SqlCompletionItem ToItem(string dialectId, SqlKnownObject known) =>
        new(known.Name, Quote(dialectId, known.Name), known.Kind, known.Detail);

    /// <summary>Quotes a name that is not a plain identifier, the way the dialect does.</summary>
    internal static string Quote(string dialectId, string name)
    {
        if (name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_') && name.All(c => char.IsLetterOrDigit(c) || c == '_'))
        {
            return name;
        }

        return dialectId switch
        {
            SqlDialectIds.TSql => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]",
            SqlDialectIds.MySql or SqlDialectIds.MariaDb => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`",
            _ => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
        };
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';

    /// <summary>The name before the dot at <paramref name="dot"/>, unquoted; <c>null</c> when there is none to read.</summary>
    private static string? ReadQualifier(string text, int dot)
    {
        var end = dot;
        if (end == 0)
        {
            return null;
        }

        var closing = text[end - 1];
        var opening = closing switch { '"' => '"', '`' => '`', ']' => '[', _ => '\0' };
        if (opening != '\0')
        {
            var open = text.LastIndexOf(opening, end - 2);
            return open < 0 || end - 2 - open < 0 ? null : text.Substring(open + 1, end - 2 - open);
        }

        var start = end;
        while (start > 0 && IsWordChar(text[start - 1]))
        {
            start--;
        }

        return start == end ? null : text.Substring(start, end - start);
    }

    /// <summary>Whether the text after the last token (only blanks and comments) leaves a line comment open at its end.</summary>
    private static bool InLineComment(string text, int lastTokenEnd, SqlLexerProfile profile)
    {
        var tail = text.AsSpan(lastTokenEnd);
        var lineStart = tail.LastIndexOf('\n') + 1;
        var line = tail[lineStart..];
        var dash = line.IndexOf("--", StringComparison.Ordinal);
        if (dash >= 0 && (!profile.DashDashNeedsSpace || dash + 2 >= line.Length || char.IsWhiteSpace(line[dash + 2])))
        {
            return !InsideBlockCommentEnd(line, dash);
        }

        return profile.HashComments && line.IndexOf('#') >= 0;
    }

    // "/* a */ -- x" is still a line comment; "/* -- */" closed before the caret is not. The tail holds only comments
    // and blanks, so a line-comment marker counts unless a "*/" closes after it.
    private static bool InsideBlockCommentEnd(ReadOnlySpan<char> line, int dash) =>
        line[dash..].IndexOf("*/", StringComparison.Ordinal) >= 0;
}
