using System.Text;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Masks with the same lexer the splitter and the classifier use. When in doubt (unterminated text, or a backslash that
/// the server may read either way) it refuses, rather than let part of a value through.
/// </summary>
internal sealed class SqlLiteralMasker(ISqlDialectRegistry dialects) : ISqlLiteralMasker
{
    // Words kept when names are masked. A word missing here is masked, which only costs readability.
    private static readonly HashSet<string> Keywords = new(
        ("ADD ALL ALTER AND ANY AS ASC BEGIN BETWEEN BIGINT BINARY BIT BOOLEAN BY CASCADE CASE CAST CHAR CHECK COALESCE COLUMN COMMIT CONSTRAINT "
        + "COUNT CREATE CROSS CURRENT_DATE CURRENT_TIMESTAMP DATE DATETIME DECIMAL DECLARE DEFAULT DELETE DESC DISTINCT DOUBLE DROP ELSE END "
        + "ESCAPE EXCEPT EXEC EXISTS EXPLAIN FALSE FETCH FIRST FLOAT FOLLOWING FOR FOREIGN FROM FULL FUNCTION GROUP HAVING IF ILIKE IN INDEX INNER "
        + "INSERT INT INTEGER INTERSECT INTERVAL INTO IS JOIN KEY LAST LEFT LIKE LIMIT MAX MERGE MIN NATURAL NEXT NOT NULL NULLIF NULLS NUMERIC "
        + "OFFSET ON ONLY OR ORDER OUTER OVER PARTITION PRECEDING PRIMARY PROCEDURE RANGE REAL RECURSIVE REFERENCES RETURNING RIGHT ROLLBACK ROW "
        + "ROWS SELECT SET SMALLINT SUM TABLE TEXT THEN TIME TIMESTAMP TOP TRANSACTION TRIGGER TRUE TRUNCATE UNBOUNDED UNION UNIQUE UPDATE USING "
        + "VALUES VARCHAR VIEW WHEN WHERE WINDOW WITH AVG LOWER UPPER SUBSTRING TRIM LENGTH ROUND EXTRACT CONVERT NOW ROW_NUMBER RANK DENSE_RANK LAG LEAD")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.OrdinalIgnoreCase);

    public Result<MaskedSql> Mask(string connectorId, string sql, bool maskNames, IDictionary<string, string> originals)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(originals);

        var profile = SqlLexerProfile.For(dialects.Resolve(connectorId).Id);
        var spans = Scan(sql, profile, backslash: false);
        if (profile.BackslashAmbiguous)
        {
            var other = Scan(sql, profile, backslash: true);
            if (spans is null || other is null || !spans.SequenceEqual(other))
            {
                return Ambiguous;
            }
        }

        if (spans is null)
        {
            return Ambiguous;
        }

        var names = new MarkerIndex("[[n", originals);
        var values = new MarkerIndex("[[v", originals);
        var text = new StringBuilder(sql.Length);
        var copied = 0;
        foreach (var span in spans)
        {
            if (span.IsName && !maskNames)
            {
                continue;
            }

            text.Append(sql, copied, span.Start - copied);
            text.Append((span.IsName ? names : values).MarkerOf(sql[span.Start..span.End]));
            copied = span.End;
        }

        text.Append(sql, copied, sql.Length - copied);
        return new MaskedSql(text.ToString(), new Dictionary<string, string>(originals));
    }

    private static Error Ambiguous { get; } = Error.Validation(
        "ai.mask_ambiguous", "The statement cannot be masked with certainty (unclosed quote or comment, or an ambiguous backslash), so it is not sent.");

    /// <summary>The markers of one kind already in the originals, by original text, so that a repeated text keeps its marker.</summary>
    private sealed class MarkerIndex
    {
        private readonly string _prefix;
        private readonly IDictionary<string, string> _originals;
        private readonly Dictionary<string, string> _markers = new(StringComparer.Ordinal);
        private int _count;

        public MarkerIndex(string prefix, IDictionary<string, string> originals)
        {
            _prefix = prefix;
            _originals = originals;
            foreach (var pair in originals.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                _count++;
                _markers.TryAdd(pair.Value, pair.Key);
            }
        }

        public string MarkerOf(string original)
        {
            if (!_markers.TryGetValue(original, out var marker))
            {
                marker = _prefix + ++_count + "]]";
                _markers.Add(original, marker);
                _originals[marker] = original;
            }

            return marker;
        }
    }

    private readonly record struct Span(int Start, int End, bool IsName);

    private static List<Span>? Scan(string sql, SqlLexerProfile profile, bool backslash)
    {
        var lexer = new SqlLexer(sql, profile, backslash);
        var spans = new List<Span>();
        var previousEnd = 0;
        while (true)
        {
            var token = lexer.Next();

            // Whatever the lexer skipped is white space or a comment; a comment may carry data.
            AddComment(sql, previousEnd, token.Start, spans);
            if (token.Kind == SqlTokenKind.End)
            {
                return lexer.Unterminated ? null : spans;
            }

            previousEnd = token.End;
            var first = sql[token.Start];
            if (token.Kind == SqlTokenKind.Opaque)
            {
                var doubleQuotedString = first == '"' && profile.BackslashAmbiguous && profile.HashComments;
                var identifier = !doubleQuotedString && first is '"' or '`' or '[';
                spans.Add(new Span(token.Start, token.End, identifier));
            }
            else if (token.Kind == SqlTokenKind.Word)
            {
                if (!Keywords.Contains(sql[token.Start..token.End]))
                {
                    spans.Add(new Span(token.Start, token.End, IsName: true));
                }
            }
            else if (char.IsDigit(first))
            {
                var end = token.End;
                while (end < sql.Length && (char.IsAsciiLetterOrDigit(sql[end]) || sql[end] == '.'
                    || (sql[end] is '+' or '-' && sql[end - 1] is 'e' or 'E')))
                {
                    end++;
                }

                spans.Add(new Span(token.Start, end, IsName: false));
                lexer.Position = end;
                previousEnd = end;
            }
        }
    }

    private static void AddComment(string sql, int start, int end, List<Span> spans)
    {
        while (start < end && char.IsWhiteSpace(sql[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(sql[end - 1]))
        {
            end--;
        }

        if (end > start)
        {
            spans.Add(new Span(start, end, IsName: false));
        }
    }
}
