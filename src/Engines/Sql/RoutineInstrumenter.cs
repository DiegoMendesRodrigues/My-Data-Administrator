using System.Text;
using MyDataAdministrator.Application.Abstractions.Debugging;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Finds where each statement of a PL/pgSQL body starts, reading the tokens of the same lexer as the rest of the engine. Only
/// the block structure is parsed; anything else is skipped up to its semicolon, and what does not fit is refused.
/// </summary>
internal sealed class RoutineInstrumenter : IRoutineInstrumenter
{
    private const string ProbeVariable = "mda_probe__";

    public Result<RoutineInstrumentation> Instrument(
        string body, IReadOnlyList<string> parameters, Func<int, IReadOnlyList<DebugVariable>, string> probe)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(probe);
        var parser = new Parser(body, parameters);
        var error = parser.Parse();
        if (error is not null)
        {
            return error;
        }

        var text = new StringBuilder(body.Length * 2);
        var lines = new List<int>();
        var copied = 0;
        var line = 1;
        var counted = 0;
        void CopyUpTo(int offset)
        {
            text.Append(body, copied, offset - copied);
            copied = offset;
        }

        CopyUpTo(parser.DeclarationOffset);
        text.Append(parser.HasDeclare ? $" {ProbeVariable} boolean;" : $"DECLARE {ProbeVariable} boolean; ");
        foreach (var (offset, variables) in parser.Statements)
        {
            line += body.AsSpan(counted, offset - counted).Count('\n');
            counted = offset;
            var expression = probe(line, variables);
            if (expression.AsSpan().IndexOfAny('\r', '\n') >= 0)
            {
                throw new ArgumentException("A probe cannot add lines.", nameof(probe));
            }

            CopyUpTo(offset);
            text.Append(ProbeVariable).Append(" := ").Append(expression).Append("; ");
            lines.Add(line);
        }

        CopyUpTo(body.Length);
        return new RoutineInstrumentation(text.ToString(), [.. lines.Distinct()]);
    }

    private sealed class Refused(Error error) : Exception
    {
        public Error Error { get; } = error;
    }

    private sealed class Parser
    {
        private readonly string _body;
        private readonly List<LexToken> _tokens = [];
        private readonly List<DebugVariable> _scope;
        private readonly bool _unterminated;
        private int _index;

        public Parser(string body, IReadOnlyList<string> parameters)
        {
            _body = body;
            _scope = [.. parameters.Where(p => p.Length > 0).Select(p => new DebugVariable(p, false))];
            var lexer = new SqlLexer(body, SqlLexerProfile.For(SqlDialectIds.PgSql), backslashEscapes: false);
            LexToken token;
            do
            {
                token = lexer.Next();
                _tokens.Add(token);
            }
            while (token.Kind != SqlTokenKind.End);
            _unterminated = lexer.Unterminated;
        }

        public List<(int Offset, IReadOnlyList<DebugVariable> Variables)> Statements { get; } = [];

        /// <summary>Where the probe variable is declared: after the outer <c>DECLARE</c>, or before the outer <c>BEGIN</c>.</summary>
        public int DeclarationOffset { get; private set; }

        public bool HasDeclare { get; private set; }

        private LexToken Current => _tokens[_index];

        public Error? Parse()
        {
            try
            {
                if (_unterminated)
                {
                    throw Unclear();
                }

                if (_tokens.Any(t => t.Kind == SqlTokenKind.Word && Text(t).Equals(ProbeVariable, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new Refused(Error.Unsupported("debug.name_in_use", $"The routine already uses the name {ProbeVariable}."));
                }

                SkipOptions();
                SkipLabels();
                HasDeclare = Is("DECLARE");
                DeclarationOffset = HasDeclare ? Current.End : Current.Start;
                Block(0);
                if (Current.Kind == SqlTokenKind.Terminator)
                {
                    _index++;
                }

                return Current.Kind == SqlTokenKind.End ? null : throw Unclear();
            }
            catch (Refused refused)
            {
                return refused.Error;
            }
        }

        private static Refused Unclear() =>
            new(Error.Unsupported("debug.body_unclear", "The body of the routine could not be read with certainty."));

        // #variable_conflict and #print_strict_params are options that take the rest of their line.
        private void SkipOptions()
        {
            while (IsSymbol('#'))
            {
                var end = _body.IndexOf('\n', Current.Start);
                while (Current.Kind != SqlTokenKind.End && (end < 0 || Current.Start < end))
                {
                    _index++;
                }
            }
        }

        private void SkipLabels()
        {
            while (IsSymbol('<') && _tokens[_index + 1].Kind == SqlTokenKind.Symbol && _body[_tokens[_index + 1].Start] == '<')
            {
                _index += 2;
                _index++;
                Expect('>');
                Expect('>');
            }
        }

        private void Block(int depth)
        {
            // A deeper nesting than anyone writes would only exhaust the stack.
            if (depth > 100)
            {
                throw Unclear();
            }

            var outer = _scope.Count;
            if (Is("DECLARE"))
            {
                Declarations();
            }

            Expect("BEGIN");
            List(depth, "END", "EXCEPTION");
            if (Is("EXCEPTION"))
            {
                _index++;
                while (Is("WHEN"))
                {
                    _index++;
                    SkipPast("THEN");
                    List(depth, "WHEN", "END");
                }
            }

            Expect("END");
            SkipEndLabel();
            _scope.RemoveRange(outer, _scope.Count - outer);
        }

        private void Declarations()
        {
            while (!Is("BEGIN"))
            {
                if (Is("DECLARE"))
                {
                    _index++;
                    continue;
                }

                var name = Current;
                if (name.Kind != SqlTokenKind.Word && !(name.Kind == SqlTokenKind.Opaque && _body[name.Start] == '"'))
                {
                    throw Unclear();
                }

                _index++;
                if (Is("CONSTANT"))
                {
                    _index++;
                }

                var isRecord = Is("RECORD");
                var isCursor = false;
                var parentheses = 0;
                while (Current.Kind != SqlTokenKind.Terminator || parentheses > 0)
                {
                    if (Current.Kind == SqlTokenKind.End)
                    {
                        throw Unclear();
                    }

                    parentheses += IsSymbol('(') ? 1 : IsSymbol(')') ? -1 : 0;
                    isCursor |= parentheses == 0 && Is("CURSOR");
                    _index++;
                }

                _index++;
                if (!isCursor)
                {
                    Declare(new DebugVariable(Text(name), isRecord));
                }
            }
        }

        private void Declare(DebugVariable variable)
        {
            // An inner declaration hides the outer one; the name appears once.
            var hidden = _scope.FindIndex(v => v.Name.Equals(variable.Name, StringComparison.OrdinalIgnoreCase));
            if (hidden < 0)
            {
                _scope.Add(variable);
            }
        }

        private void List(int depth, params string[] terminators)
        {
            while (!terminators.Any(Is) && !(terminators.Contains("END") && (Is("ELSE") || Is("ELSIF") || Is("ELSEIF") || Is("WHEN"))))
            {
                Statement(depth + 1);
            }
        }

        private void Statement(int depth)
        {
            if (depth > 100 || Current.Kind == SqlTokenKind.End || Current.Kind == SqlTokenKind.Terminator)
            {
                throw Unclear();
            }

            Statements.Add((Current.Start, [.. _scope]));
            SkipLabels();
            if (Is("DECLARE") || Is("BEGIN"))
            {
                Block(depth);
            }
            else if (Is("IF"))
            {
                _index++;
                SkipPast("THEN");
                List(depth, "END");
                while (Is("ELSIF") || Is("ELSEIF"))
                {
                    _index++;
                    SkipPast("THEN");
                    List(depth, "END");
                }

                Else(depth);
                Expect("END");
                Expect("IF");
            }
            else if (Is("CASE"))
            {
                _index++;
                SkipUpTo("WHEN");
                while (Is("WHEN"))
                {
                    _index++;
                    SkipPast("THEN");
                    List(depth, "END");
                }

                Else(depth);
                Expect("END");
                Expect("CASE");
            }
            else if (Is("LOOP"))
            {
                _index++;
                LoopBody(depth);
            }
            else if (Is("WHILE") || Is("FOREACH"))
            {
                _index++;
                SkipPast("LOOP");
                LoopBody(depth);
            }
            else if (Is("FOR"))
            {
                For(depth);
            }
            else
            {
                Simple();
                return;
            }

            Expect(SqlTokenKind.Terminator);
        }

        private void Else(int depth)
        {
            if (Is("ELSE"))
            {
                _index++;
                List(depth, "END");
            }
        }

        private void For(int depth)
        {
            _index++;
            var targets = new List<string>();
            while (!Is("IN"))
            {
                if (Current.Kind == SqlTokenKind.Word || (Current.Kind == SqlTokenKind.Opaque && _body[Current.Start] == '"'))
                {
                    targets.Add(Text(Current));
                }
                else if (!IsSymbol(','))
                {
                    throw Unclear();
                }

                _index++;
            }

            SkipPast("LOOP");
            var outer = _scope.Count;
            // A target that was not declared is the integer of a counting loop.
            foreach (var target in targets)
            {
                Declare(new DebugVariable(target, false));
            }

            LoopBody(depth);
            _scope.RemoveRange(outer, _scope.Count - outer);
        }

        private void LoopBody(int depth)
        {
            List(depth, "END");
            Expect("END");
            Expect("LOOP");
            SkipEndLabel();
        }

        private void Simple()
        {
            if (Current.Kind != SqlTokenKind.Word && !(Current.Kind == SqlTokenKind.Opaque && _body[Current.Start] == '"'))
            {
                throw Unclear();
            }

            var next = _tokens[_index + 1];
            var assignment = next.Kind == SqlTokenKind.Symbol && _body[next.Start] is ':' or '=' or '.' or '[';
            if (!assignment && (Is("COMMIT") || Is("ROLLBACK")))
            {
                throw new Refused(Error.Unsupported("debug.transaction_control", "The routine commits or rolls back."));
            }

            while (Current.Kind != SqlTokenKind.Terminator)
            {
                if (Current.Kind == SqlTokenKind.End)
                {
                    throw Unclear();
                }

                _index++;
            }

            _index++;
        }

        private void SkipPast(string keyword)
        {
            SkipUpTo(keyword);
            _index++;
        }

        // Up to a keyword outside parentheses and outside CASE expressions, which have their own WHEN, THEN and END.
        private void SkipUpTo(string keyword)
        {
            var parentheses = 0;
            var cases = 0;
            while (true)
            {
                if (Current.Kind is SqlTokenKind.End or SqlTokenKind.Terminator)
                {
                    throw Unclear();
                }

                parentheses += IsSymbol('(') ? 1 : IsSymbol(')') ? -1 : 0;
                // A reserved word after a dot or AS is a name.
                var isName = _index > 0 && (_body[_tokens[_index - 1].Start] == '.' || Text(_tokens[_index - 1]).Equals("AS", StringComparison.OrdinalIgnoreCase));
                if (!isName && parentheses == 0 && cases == 0 && Is(keyword))
                {
                    return;
                }

                if (!isName && Is("CASE"))
                {
                    cases++;
                }
                else if (!isName && cases > 0 && Is("END"))
                {
                    cases--;
                }

                _index++;
            }
        }

        private void SkipEndLabel()
        {
            if (Current.Kind == SqlTokenKind.Word)
            {
                _index++;
            }
        }

        private string Text(LexToken token) => _body[token.Start..token.End];

        private bool Is(string keyword) =>
            Current.Kind == SqlTokenKind.Word && _body.AsSpan(Current.Start, Current.End - Current.Start).Equals(keyword, StringComparison.OrdinalIgnoreCase);

        private bool IsSymbol(char symbol) => Current.Kind == SqlTokenKind.Symbol && _body[Current.Start] == symbol;

        private void Expect(string keyword)
        {
            if (!Is(keyword))
            {
                throw Unclear();
            }

            _index++;
        }

        private void Expect(char symbol)
        {
            if (!IsSymbol(symbol))
            {
                throw Unclear();
            }

            _index++;
        }

        private void Expect(SqlTokenKind kind)
        {
            if (Current.Kind != kind)
            {
                throw Unclear();
            }

            _index++;
        }
    }
}
