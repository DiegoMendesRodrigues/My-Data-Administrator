namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// A word (upper-cased keyword or identifier) or a single symbol; opaque literals become <c>?</c>. <see cref="QuotedName"/> is the
/// upper-cased text of a <c>"name"</c>, only in the dialects where a quoted name can call a function of the server.
/// <see cref="MayBeSkipped"/> marks what is inside <c>/*!99999 ... */</c>: only some versions of the server run it.
/// </summary>
internal readonly record struct SqlToken(string Text, bool IsWord, string? QuotedName = null, bool MayBeSkipped = false);

/// <summary>A statement found by <see cref="StatementScanner"/>; <see cref="Tokens"/> is filled only when asked for.</summary>
internal sealed record ScannedStatement(int Start, int Length, int ExtentEnd, IReadOnlyList<SqlToken> Tokens);

/// <summary>The scanned text.</summary>
internal sealed record ScanResult(IReadOnlyList<ScannedStatement> Statements, bool IsComplete, bool HasBatchRepeat);

/// <summary>
/// Splits a text into statements on top of <see cref="SqlLexer"/>. The splitter and the read-only
/// classifier share it, so both always agree on where a statement ends.
/// </summary>
internal static class StatementScanner
{
    public static ScanResult Scan(string sql, SqlLexerProfile profile, bool backslashEscapes, bool collectTokens)
    {
        var lexer = new SqlLexer(sql, profile, backslashEscapes);
        var statements = new List<(int Start, int Length, List<SqlToken> Tokens)>();
        var tokens = new List<SqlToken>();
        var start = -1;
        var end = -1;
        var inBody = false;
        var plsqlBody = false;
        var caseDepth = 0;
        var psqlDepth = 0;
        var psqlStarted = false;
        var firstWords = new List<string>(6);
        var previousWord = string.Empty;
        var batchRepeat = false;

        void Flush()
        {
            if (start >= 0)
            {
                statements.Add((start, end - start, tokens));
            }

            tokens = [];
            start = -1;
            end = -1;
            inBody = false;
            plsqlBody = false;
            caseDepth = 0;
            psqlDepth = 0;
            psqlStarted = false;
            firstWords.Clear();
            previousWord = string.Empty;
        }

        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == SqlTokenKind.End)
            {
                Flush();
                break;
            }

            if (profile.SlashTerminator && token.Kind == SqlTokenKind.Symbol && sql[token.Start] == '/' && IsAloneOnLine(sql, token))
            {
                Flush();
                continue;
            }

            if (token.Kind == SqlTokenKind.Terminator && !inBody && !plsqlBody)
            {
                Flush();
                continue;
            }

            if (token.Kind == SqlTokenKind.Word && IsLineCommand(sql, token, profile, start < 0, out var command, out var next, out var argument))
            {
                if (command == LineCommand.Go)
                {
                    Flush();
                    batchRepeat |= argument.Length > 0 && argument != "1";
                }
                else
                {
                    lexer.Delimiter = argument;
                }

                lexer.Position = next;
                continue;
            }

            if (profile.PsqlBodies && start < 0 && token.Kind == SqlTokenKind.Word && TrySetTerm(sql, token, out var terminator, out var afterSetTerm))
            {
                lexer.Delimiter = terminator;
                lexer.Position = afterSetTerm;
                continue;
            }

            if (start < 0)
            {
                start = token.Start;
            }

            end = token.End;

            if (token.Kind != SqlTokenKind.Word)
            {
                if (collectTokens)
                {
                    tokens.Add(token.Kind == SqlTokenKind.Opaque
                        ? new SqlToken(
                            "?", IsWord: false, profile.QuotedFunctionNames && sql[token.Start] == '"' ? QuotedName(sql, token) : null, lexer.InExecutableComment)
                        : new SqlToken(SymbolText(sql[token.Start]), IsWord: false, MayBeSkipped: lexer.InExecutableComment));
                }

                continue;
            }

            var upper = Upper(sql, token);
            if (collectTokens)
            {
                tokens.Add(new SqlToken(upper, IsWord: true, MayBeSkipped: lexer.InExecutableComment));
            }

            if (firstWords.Count < 6)
            {
                firstWords.Add(upper);
                plsqlBody |= profile.SlashTerminator && IsPlsqlStart(firstWords);
            }

            if (profile.PsqlBodies)
            {
                if (!inBody)
                {
                    // The body of a routine or EXECUTE BLOCK starts at AS (declarations come before BEGIN, with semicolons).
                    inBody = upper == "AS" && IsPsqlRoutine(firstWords);
                    psqlDepth = 0;
                    psqlStarted = false;
                }
                else if (upper == "BEGIN")
                {
                    psqlDepth++;
                    psqlStarted = true;
                }
                else if (upper == "CASE")
                {
                    caseDepth++;
                }
                else if (upper == "END")
                {
                    if (caseDepth > 0)
                    {
                        caseDepth--;
                    }
                    else
                    {
                        psqlDepth--;
                        inBody = !(psqlStarted && psqlDepth <= 0);
                    }
                }

                previousWord = upper;
                continue;
            }

            if (!inBody)
            {
                inBody = (profile.TriggerBodies && upper == "BEGIN" && IsCreateTrigger(firstWords))
                    || (profile.AtomicBodies && upper == "ATOMIC" && previousWord == "BEGIN" && IsCreateRoutine(firstWords));
            }
            else if (upper == "CASE")
            {
                caseDepth++;
            }
            else if (upper == "END")
            {
                if (caseDepth > 0)
                {
                    caseDepth--;
                }
                else
                {
                    inBody = false;
                }
            }

            previousWord = upper;
        }

        var result = new List<ScannedStatement>(statements.Count);
        for (var i = 0; i < statements.Count; i++)
        {
            var extentEnd = i + 1 < statements.Count ? statements[i + 1].Start : sql.Length;
            result.Add(new ScannedStatement(statements[i].Start, statements[i].Length, extentEnd, statements[i].Tokens));
        }

        return new ScanResult(result, !lexer.Unterminated, batchRepeat);
    }

    private static readonly string[] AsciiSymbols = [.. Enumerable.Range(0, 128).Select(c => ((char)c).ToString())];

    private static string SymbolText(char symbol) => symbol < AsciiSymbols.Length ? AsciiSymbols[symbol] : symbol.ToString();

    private static string Upper(string sql, LexToken token) =>
        string.Create(token.End - token.Start, (sql, token.Start), static (span, source) =>
            source.sql.AsSpan(source.Start, span.Length).ToUpperInvariant(span));

    private static string QuotedName(string sql, LexToken token) =>
        sql[(token.Start + 1)..Math.Max(token.Start + 1, token.End - 1)].Replace("\"\"", "\"", StringComparison.Ordinal).ToUpperInvariant();

    private enum LineCommand
    {
        Go,
        Delimiter,
    }

    /// <summary><c>GO [n]</c> (T-SQL) or <c>DELIMITER xx</c> (MySQL, MariaDB), alone on its line.</summary>
    private static bool IsLineCommand(
        string sql, LexToken token, SqlLexerProfile profile, bool atStatementStart, out LineCommand command, out int next, out string argument)
    {
        command = default;
        next = 0;
        argument = string.Empty;
        var word = sql.AsSpan(token.Start, token.End - token.Start);
        var isGo = profile.GoSeparator && word.Equals("GO", StringComparison.OrdinalIgnoreCase);
        var isDelimiter = profile.DelimiterCommand && atStatementStart && word.Equals("DELIMITER", StringComparison.OrdinalIgnoreCase);
        if (!isGo && !isDelimiter)
        {
            return false;
        }

        // Only white space may come before it on its line.
        for (var i = token.Start - 1; i >= 0 && sql[i] != '\n'; i--)
        {
            if (!char.IsWhiteSpace(sql[i]))
            {
                return false;
            }
        }

        var lineEnd = sql.IndexOf('\n', token.End);
        lineEnd = lineEnd < 0 ? sql.Length : lineEnd;
        var rest = sql.AsSpan(token.End, lineEnd - token.End).Trim();
        next = Math.Min(lineEnd + 1, sql.Length);

        if (isDelimiter)
        {
            var space = rest.IndexOfAny(' ', '\t');
            var delimiter = space < 0 ? rest : rest[..space];
            if (delimiter.IsEmpty)
            {
                return false;
            }

            command = LineCommand.Delimiter;
            argument = delimiter.ToString();
            return true;
        }

        // GO may be followed by a count and a line comment, nothing else.
        var comment = rest.IndexOf("--", StringComparison.Ordinal);
        var count = (comment < 0 ? rest : rest[..comment]).Trim();
        foreach (var c in count)
        {
            if (!char.IsDigit(c))
            {
                return false;
            }
        }

        command = LineCommand.Go;
        argument = count.ToString().TrimStart('0');
        return true;
    }

    /// <summary>A <c>/</c> that is the only thing on its line (SQL*Plus runs the buffer there).</summary>
    private static bool IsAloneOnLine(string sql, LexToken token)
    {
        for (var i = token.Start - 1; i >= 0 && sql[i] != '\n'; i--)
        {
            if (!char.IsWhiteSpace(sql[i]))
            {
                return false;
            }
        }

        for (var i = token.End; i < sql.Length && sql[i] != '\n'; i++)
        {
            if (!char.IsWhiteSpace(sql[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static readonly HashSet<string> PlsqlKinds = ["PROCEDURE", "FUNCTION", "PACKAGE", "TRIGGER", "TYPE", "LIBRARY"];

    /// <summary>An Oracle PL/SQL block: <c>BEGIN</c>, <c>DECLARE</c> or <c>CREATE [OR REPLACE] [EDITIONABLE] PROCEDURE|FUNCTION|PACKAGE|TRIGGER|TYPE</c>.</summary>
    private static bool IsPlsqlStart(List<string> words)
    {
        if (words[0] is "BEGIN" or "DECLARE")
        {
            return true;
        }

        if (words[0] != "CREATE")
        {
            return false;
        }

        var i = 1;
        if (words.Count > i + 1 && words[i] == "OR" && words[i + 1] == "REPLACE")
        {
            i += 2;
        }

        if (words.Count > i && words[i] is "EDITIONABLE" or "NONEDITIONABLE")
        {
            i++;
        }

        return words.Count > i && PlsqlKinds.Contains(words[i]);
    }

    /// <summary><c>SET TERM new old</c> (isql): the new terminator and the offset after the old one.</summary>
    private static bool TrySetTerm(string sql, LexToken token, out string terminator, out int next)
    {
        terminator = string.Empty;
        next = 0;
        if (!sql.AsSpan(token.Start, token.End - token.Start).Equals("SET", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var i = token.End;
        string? Word()
        {
            while (i < sql.Length && sql[i] is ' ' or '\t')
            {
                i++;
            }

            var from = i;
            while (i < sql.Length && !char.IsWhiteSpace(sql[i]))
            {
                i++;
            }

            return i > from ? sql[from..i] : null;
        }

        if (!string.Equals(Word(), "TERM", StringComparison.OrdinalIgnoreCase) || Word() is not { } newTerminator)
        {
            return false;
        }

        _ = Word();
        terminator = newTerminator;
        next = i;
        return true;
    }

    private static bool IsPsqlRoutine(List<string> words)
    {
        if (words.Count >= 2 && words[0] == "EXECUTE" && words[1] == "BLOCK")
        {
            return true;
        }

        if (words.Count < 2 || words[0] is not ("CREATE" or "RECREATE" or "ALTER"))
        {
            return false;
        }

        var i = 1;
        if (words.Count > i + 1 && words[i] == "OR" && words[i + 1] == "ALTER")
        {
            i += 2;
        }

        return words.Count > i && words[i] is "TRIGGER" or "PROCEDURE" or "FUNCTION" or "PACKAGE";
    }

    private static bool IsCreateTrigger(List<string> words) =>
        words.Count >= 3 && words[0] == "CREATE"
        && (words[1] == "TRIGGER" || (words[1] is "TEMP" or "TEMPORARY" && words[2] == "TRIGGER"));

    private static bool IsCreateRoutine(List<string> words)
    {
        if (words.Count < 2 || words[0] != "CREATE")
        {
            return false;
        }

        // CREATE [OR REPLACE] FUNCTION|PROCEDURE: the first four words are enough to see the kind.
        return words[1] is "FUNCTION" or "PROCEDURE" || (words.Count >= 4 && words[1] == "OR" && words[3] is "FUNCTION" or "PROCEDURE");
    }
}
