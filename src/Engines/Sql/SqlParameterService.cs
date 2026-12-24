using System.Text;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>Parameters and variables of scripts, found on the tokens of the lexer (ADR-MDA-067).</summary>
internal sealed class SqlParameterService : ISqlParameterService
{
    private static readonly HashSet<string> RoutineWords = new(StringComparer.OrdinalIgnoreCase) { "TRIGGER", "PROCEDURE", "PROC", "FUNCTION", "PACKAGE" };

    public IReadOnlyList<ScriptField> Find(string dialectId, string sql)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(sql);
        if (!Supports(dialectId))
        {
            return [];
        }

        var profile = SqlLexerProfile.For(dialectId);
        var found = Variables(profile, sql).Select(v => (v.Start, Field: new ScriptField(v.Name, ScriptFieldKind.Variable)))
            .Concat(Parameters(profile, sql).Select(p => (p.Start, Field: new ScriptField(p.Name, ScriptFieldKind.Parameter))));
        return [.. found.OrderBy(f => f.Start).Select(f => f.Field).Distinct()];
    }

    public string Substitute(string dialectId, string sql, IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(variables);
        if (variables.Count == 0 || !Supports(dialectId))
        {
            return sql;
        }

        var text = new StringBuilder(sql.Length);
        var copied = 0;
        foreach (var (start, end, name) in Variables(SqlLexerProfile.For(dialectId), sql))
        {
            if (variables.TryGetValue(name, out var value))
            {
                text.Append(sql, copied, start - copied).Append(value);
                copied = end;
            }
        }

        return text.Append(sql, copied, sql.Length - copied).ToString();
    }

    public BoundStatement Bind(string dialectId, string statement, IReadOnlyDictionary<string, object?> parameters)
    {
        ArgumentNullException.ThrowIfNull(dialectId);
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.Count == 0 || !Supports(dialectId))
        {
            return new BoundStatement(statement, []);
        }

        var marker = dialectId switch
        {
            SqlDialectIds.Oracle => ':',
            SqlDialectIds.DuckDb => '$',
            _ => '@',
        };
        var text = new StringBuilder(statement.Length);
        var names = new List<string>();
        var copied = 0;
        foreach (var (start, end, name) in Parameters(SqlLexerProfile.For(dialectId), statement))
        {
            if (!parameters.ContainsKey(name))
            {
                continue;
            }

            text.Append(statement, copied, start - copied).Append(marker).Append(name);
            copied = end;
            if (!names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }

        return new BoundStatement(text.Append(statement, copied, statement.Length - copied).ToString(), names);
    }

    private static bool Supports(string dialectId) => dialectId is not (SqlDialectIds.Ansi or SqlDialectIds.MongoDb or SqlDialectIds.Redis);

    private static List<LexToken> Tokens(SqlLexerProfile profile, string sql)
    {
        var lexer = new SqlLexer(sql, profile, profile.BackslashAmbiguous);
        var tokens = new List<LexToken>();
        for (var token = lexer.Next(); token.Kind != SqlTokenKind.End; token = lexer.Next())
        {
            tokens.Add(token);
        }

        return tokens;
    }

    private static bool IsName(char c) => char.IsLetterOrDigit(c) || c == '_';

    // ${name} may start inside a word ("tbl_${env}"), so it is looked for in the text of the code tokens only.
    private static IEnumerable<(int Start, int End, string Name)> Variables(SqlLexerProfile profile, string sql)
    {
        foreach (var token in Tokens(profile, sql))
        {
            if (token.Kind is not (SqlTokenKind.Word or SqlTokenKind.Symbol) || sql[token.End - 1] != '$'
                || token.End >= sql.Length || sql[token.End] != '{')
            {
                continue;
            }

            var end = token.End + 1;
            while (end < sql.Length && IsName(sql[end]))
            {
                end++;
            }

            if (end > token.End + 1 && end < sql.Length && sql[end] == '}' && !char.IsDigit(sql[token.End + 1]))
            {
                yield return (token.End - 1, end + 1, sql[(token.End + 1)..end]);
            }
        }
    }

    // :name, but not ::type, array slices, the :new and :old of triggers, or anything in the body of a routine.
    private static List<(int Start, int End, string Name)> Parameters(SqlLexerProfile profile, string sql)
    {
        var tokens = Tokens(profile, sql);
        var found = new List<(int, int, string)>();
        var brackets = 0;
        var atStart = true;
        var routine = false;
        var creating = false;
        var words = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var first = sql[token.Start];
            if (token.Kind == SqlTokenKind.Terminator)
            {
                // Inside the body of a routine the semicolons are part of it.
                if (!routine)
                {
                    (atStart, creating, words) = (true, false, 0);
                }

                continue;
            }

            if (token.Kind == SqlTokenKind.Word)
            {
                var word = sql[token.Start..token.End];
                if (atStart)
                {
                    atStart = false;
                    creating = word.Equals("CREATE", StringComparison.OrdinalIgnoreCase) || word.Equals("ALTER", StringComparison.OrdinalIgnoreCase);
                    routine |= word.Equals("DECLARE", StringComparison.OrdinalIgnoreCase) && profile.SlashTerminator;
                }
                else if (creating && ++words <= 4 && RoutineWords.Contains(word))
                {
                    routine = true;
                }
                else if (word.Equals("GO", StringComparison.OrdinalIgnoreCase) && profile.GoSeparator && IsAloneOnLine(sql, token))
                {
                    (atStart, creating, routine, words) = (true, false, false, 0);
                }

                continue;
            }

            atStart = false;
            if (first == '[')
            {
                brackets++;
            }
            else if (first == ']')
            {
                brackets--;
            }

            if (first != ':' || token.Kind != SqlTokenKind.Symbol || routine || brackets > 0 || i + 1 >= tokens.Count)
            {
                continue;
            }

            var name = tokens[i + 1];
            if (name.Kind != SqlTokenKind.Word || name.Start != token.End
                || (token.Start > 0 && (IsName(sql[token.Start - 1]) || sql[token.Start - 1] is ':' or ']' or ')' or '\'' or '"')))
            {
                continue;
            }

            var text = sql[name.Start..name.End];
            if (name.End < sql.Length && sql[name.End] == '.'
                && (text.Equals("new", StringComparison.OrdinalIgnoreCase) || text.Equals("old", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            // "a$" followed by "{" is the start of a variable, not part of the name.
            if (text.Contains('$', StringComparison.Ordinal))
            {
                continue;
            }

            found.Add((token.Start, name.End, text));
        }

        return found;
    }

    private static bool IsAloneOnLine(string sql, LexToken token)
    {
        var start = sql.LastIndexOfAny(['\r', '\n'], token.Start) + 1;
        var end = sql.IndexOfAny(['\r', '\n'], token.End);
        return sql.AsSpan(start, (end < 0 ? sql.Length : end) - start).Trim().Equals("GO", StringComparison.OrdinalIgnoreCase);
    }
}
