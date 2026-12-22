namespace MyDataAdministrator.Engines.Sql;

/// <summary>Kind of a lexical token.</summary>
internal enum SqlTokenKind
{
    /// <summary>A keyword or identifier.</summary>
    Word,

    /// <summary>A single symbol character.</summary>
    Symbol,

    /// <summary>A string literal, quoted identifier or dollar-quoted body (its content is never looked at).</summary>
    Opaque,

    /// <summary>The statement terminator (<c>;</c> or the current <c>DELIMITER</c>).</summary>
    Terminator,

    /// <summary>End of the text.</summary>
    End,
}

/// <summary>A token as offsets into the text, so nothing is allocated per token.</summary>
internal readonly record struct LexToken(SqlTokenKind Kind, int Start, int End);

/// <summary>
/// The only SQL lexer: the splitter and the read-only classifier both use it, so they can never read the
/// same text in two different ways (plan risk 4). It skips white space and comments, keeps strings,
/// quoted identifiers and dollar-quoted bodies as opaque tokens, and works on offsets, linearly and
/// without regular expressions, so a 20 MB document is split in a fraction of a second.
/// </summary>
internal sealed class SqlLexer(string sql, SqlLexerProfile profile, bool backslashEscapes)
{
    private int _position;
    private int _executableCommentDepth;

    /// <summary>Statement terminator; <c>DELIMITER</c> changes it (MySQL and MariaDB).</summary>
    public string Delimiter { get; set; } = ";";

    /// <summary>True when a comment, literal or quoted identifier was not terminated.</summary>
    public bool Unterminated { get; private set; }

    /// <summary>Offset of the next character to read.</summary>
    public int Position
    {
        get => _position;
        set => _position = value;
    }

    /// <summary>Reads the next token.</summary>
    public LexToken Next()
    {
        while (true)
        {
            SkipWhiteSpaceAndComments();
            if (_position >= sql.Length)
            {
                return new LexToken(SqlTokenKind.End, sql.Length, sql.Length);
            }

            var start = _position;
            var c = sql[_position];

            // A closing */ of an executable comment (/*! ... */) is not code.
            if (_executableCommentDepth > 0 && c == '*' && Peek(_position + 1) == '/')
            {
                _executableCommentDepth--;
                _position += 2;
                continue;
            }

            if (MatchesDelimiter(_position))
            {
                _position += Delimiter.Length;
                return new LexToken(SqlTokenKind.Terminator, start, _position);
            }

            if (c is '\'' or '"' || (c == '`' && profile.Backticks))
            {
                ReadQuoted(c, BackslashApplies(c));
                CheckHiddenCommentEnd(start);
                return new LexToken(SqlTokenKind.Opaque, start, _position);
            }

            if (c == '[' && profile.Brackets)
            {
                ReadBracketed();
                return new LexToken(SqlTokenKind.Opaque, start, _position);
            }

            if (c == '$' && profile.DollarQuoting && TryReadDollarQuoted())
            {
                return new LexToken(SqlTokenKind.Opaque, start, _position);
            }

            if (IsWordStart(c))
            {
                _position++;
                while (_position < sql.Length && (IsWordStart(sql[_position]) || char.IsDigit(sql[_position]) || sql[_position] == '$') && !MatchesDelimiter(_position))
                {
                    _position++;
                }

                // E'...' (PostgreSQL, DuckDB): the prefix belongs to the literal, and only this form takes backslash escapes.
                if (profile.EscapeStrings && _position - start == 1 && char.ToUpperInvariant(sql[start]) == 'E' && Peek(_position) == '\'')
                {
                    ReadQuoted('\'', backslash: true);
                    return new LexToken(SqlTokenKind.Opaque, start, _position);
                }

                // q'[...]' and nq'[...]' (Oracle): the delimiter after the quote decides where the literal ends.
                if (profile.AlternativeQuoting && Peek(_position) == '\'' && IsAlternativeQuotePrefix(start) && TryReadAlternativeQuoted())
                {
                    return new LexToken(SqlTokenKind.Opaque, start, _position);
                }

                return new LexToken(SqlTokenKind.Word, start, _position);
            }

            _position++;
            return new LexToken(SqlTokenKind.Symbol, start, _position);
        }
    }

    private bool IsWordStart(char c) => char.IsLetter(c) || c == '_' || (profile.NonAsciiWords && c >= '\u0080' && !IsSpace(c));

    private bool IsSpace(char c) => char.IsWhiteSpace(c) && (c < '\u0080' || !profile.AsciiSpacesOnly);

    /// <summary>
    /// A server older than the version of a <c>/*!99999 ... */</c> comment skips it up to the first <c>*/</c>, while the content is
    /// read here as code: a <c>*/</c> inside one of its strings or line comments ends it in another place, so the text is ambiguous.
    /// </summary>
    private void CheckHiddenCommentEnd(int start) =>
        Unterminated |= _executableCommentDepth > 0 && sql.AsSpan(start, _position - start).Contains("*/", StringComparison.Ordinal);

    private bool IsAlternativeQuotePrefix(int start) =>
        _position - start == 1 ? char.ToUpperInvariant(sql[start]) == 'Q'
        : _position - start == 2 && char.ToUpperInvariant(sql[start]) == 'N' && char.ToUpperInvariant(sql[start + 1]) == 'Q';

    /// <summary>At the quote of <c>q'X...X'</c>; false (and nothing consumed) when the delimiter is not valid.</summary>
    private bool TryReadAlternativeQuoted()
    {
        var delimiter = Peek(_position + 1);
        if (delimiter == '\0' || char.IsWhiteSpace(delimiter) || delimiter == '\'')
        {
            return false;
        }

        var closing = delimiter switch { '[' => ']', '{' => '}', '(' => ')', '<' => '>', _ => delimiter };
        var i = _position + 2;
        while (i + 1 < sql.Length)
        {
            if (sql[i] == closing && sql[i + 1] == '\'')
            {
                _position = i + 2;
                return true;
            }

            i++;
        }

        _position = sql.Length;
        Unterminated = true;
        return true;
    }

    private bool BackslashApplies(char quote) => backslashEscapes && quote is '\'' or '"';

    private bool MatchesDelimiter(int index) =>
        // The first character settles almost every call: this runs once per character of every word.
        sql[index] == Delimiter[0] && index + Delimiter.Length <= sql.Length && string.CompareOrdinal(sql, index, Delimiter, 0, Delimiter.Length) == 0;

    private char Peek(int index) => index < sql.Length ? sql[index] : '\0';

    private void SkipWhiteSpaceAndComments()
    {
        while (_position < sql.Length)
        {
            var c = sql[_position];
            if (IsSpace(c))
            {
                _position++;
            }
            else if (c == '-' && Peek(_position + 1) == '-' && (!profile.DashDashNeedsSpace || IsSpaceOrEnd(_position + 2)))
            {
                SkipLine();
            }
            else if (c == '#' && profile.HashComments)
            {
                SkipLine();
            }
            else if (c == '/' && Peek(_position + 1) == '*')
            {
                if (profile.ExecutableComments && TryEnterExecutableComment())
                {
                    // /*! ... */ and /*M! ... */ run on the server: the content is lexed as code.
                }
                else if (!SkipBlockComment())
                {
                    return;
                }
            }
            else
            {
                return;
            }
        }
    }

    private bool TryEnterExecutableComment()
    {
        var after = Peek(_position + 2) == '!' ? _position + 3 : Peek(_position + 2) == 'M' && Peek(_position + 3) == '!' ? _position + 4 : -1;
        if (after < 0)
        {
            return false;
        }

        while (char.IsDigit(Peek(after)))
        {
            after++;
        }

        _position = after;
        _executableCommentDepth++;
        return true;
    }

    private bool IsSpaceOrEnd(int index) => index >= sql.Length || sql[index] is <= ' ' or '\u007f';

    private void SkipLine()
    {
        var start = _position;
        var end = sql.AsSpan(start).IndexOfAny('\r', '\n');
        while (end >= 0 && sql[start + end] == '\r' && Peek(start + end + 1) != '\n' && !profile.CarriageReturnEndsComment)
        {
            // A lone CR ends the comment on some servers and not on others: what follows cannot be told from code.
            Unterminated = true;
            var next = sql.AsSpan(start + end + 1).IndexOfAny('\r', '\n');
            end = next < 0 ? -1 : end + 1 + next;
        }

        _position = end < 0 ? sql.Length : start + end + 1;
        CheckHiddenCommentEnd(start);
    }

    /// <returns>False when the comment is not terminated (the rest of the text is consumed).</returns>
    private bool SkipBlockComment()
    {
        var depth = 1;
        var i = _position + 2;
        while (i < sql.Length)
        {
            if (sql[i] == '*' && Peek(i + 1) == '/')
            {
                i += 2;
                if (--depth == 0)
                {
                    _position = i;
                    return true;
                }
            }
            else if (profile.NestedComments && sql[i] == '/' && Peek(i + 1) == '*')
            {
                depth++;
                i += 2;
            }
            else
            {
                i++;
            }
        }

        _position = sql.Length;
        Unterminated = true;
        return false;
    }

    private void ReadQuoted(char quote, bool backslash)
    {
        _position++;
        while (_position < sql.Length)
        {
            var c = sql[_position];
            if (c == quote)
            {
                if (Peek(_position + 1) == quote)
                {
                    _position += 2;
                    continue;
                }

                _position++;
                return;
            }

            _position += backslash && c == '\\' ? 2 : 1;
        }

        _position = sql.Length;
        Unterminated = true;
    }

    private void ReadBracketed()
    {
        _position++;
        while (_position < sql.Length)
        {
            if (sql[_position] == ']')
            {
                if (Peek(_position + 1) == ']')
                {
                    _position += 2;
                    continue;
                }

                _position++;
                return;
            }

            _position++;
        }

        _position = sql.Length;
        Unterminated = true;
    }

    /// <summary>PostgreSQL dollar quoting: <c>$$</c> or <c>$tag$</c>; <c>$1</c> is a parameter, not a tag.</summary>
    private bool TryReadDollarQuoted()
    {
        var j = _position + 1;
        while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] == '_'))
        {
            j++;
        }

        if (j >= sql.Length || sql[j] != '$' || (j > _position + 1 && char.IsDigit(sql[_position + 1])))
        {
            return false;
        }

        var tag = sql.AsSpan(_position, j - _position + 1);
        var end = sql.AsSpan(j + 1).IndexOf(tag, StringComparison.Ordinal);
        if (end < 0)
        {
            _position = sql.Length;
            Unterminated = true;
            return true;
        }

        _position = j + 1 + end + tag.Length;
        return true;
    }
}
