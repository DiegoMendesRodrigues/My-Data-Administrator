using System.Text;
using MyDataAdministrator.Application.Abstractions.Sql;

namespace MyDataAdministrator.Engines.Sql;

/// <summary>
/// Rewrites a simple CHECK expression for another dialect (ADR-MDA-073). The result is built from the tokens that are accepted,
/// never copied from the source text: columns of the table, comparisons, IN, BETWEEN, IS [NOT] NULL, AND, OR, NOT, parentheses
/// and literals. Anything else (functions, casts, operators, hexadecimal, backslashes) gives null.
/// </summary>
internal sealed class SqlCheckTranslator(ISqlDialectRegistry dialects) : ISqlCheckTranslator
{
    private const int MaxLength = 4_000;
    private static readonly string[] Keywords = ["AND", "OR", "NOT", "IN", "BETWEEN", "IS", "NULL"];

    public string? Translate(string sourceDialect, string targetDialect, string expression, IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(columns);
        if (expression.Length > MaxLength || expression.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        var profile = SqlLexerProfile.For(dialects.Resolve(sourceDialect).Id);
        var lexer = new SqlLexer(expression, profile, backslashEscapes: false);
        var target = targetDialect;
        var parts = new List<string>();
        var depth = 0;
        var operand = false;
        while (true)
        {
            var token = lexer.Next();
            if (token.Kind == SqlTokenKind.End)
            {
                break;
            }

            var text = expression[token.Start..token.End];
            switch (token.Kind)
            {
                case SqlTokenKind.Opaque when text[0] == '\'':
                    parts.Add(Literal(text[1..^1], target));
                    operand = true;
                    break;

                case SqlTokenKind.Opaque when text[0] is '"' or '[' or '`':
                    var name = Unquote(text);
                    if (Column(name, columns) is not { } quoted)
                    {
                        return null;
                    }

                    parts.Add(Quote(quoted, target));
                    operand = true;
                    break;

                case SqlTokenKind.Word:
                    // N'text': the prefix belongs to the literal that follows.
                    if (text is "N" or "n" && token.End < expression.Length && expression[token.End] == '\'')
                    {
                        break;
                    }

                    if (Keywords.Contains(text, StringComparer.OrdinalIgnoreCase))
                    {
                        parts.Add(text.ToUpperInvariant());
                        operand = text.Equals("NULL", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (Column(text, columns) is { } column)
                    {
                        parts.Add(Quote(column, target));
                        operand = true;
                    }
                    else
                    {
                        return null;
                    }

                    break;

                case SqlTokenKind.Symbol when char.IsAsciiDigit(text[0]):
                    var number = new StringBuilder(text);
                    var end = token.End;
                    while (end < expression.Length && (char.IsAsciiDigit(expression[end]) || (expression[end] == '.' && !number.ToString().Contains('.', StringComparison.Ordinal))))
                    {
                        number.Append(expression[end++]);
                    }

                    // Hexadecimal, exponents and other suffixes are not translated.
                    if (end < expression.Length && (char.IsLetter(expression[end]) || expression[end] == '_'))
                    {
                        return null;
                    }

                    lexer.Position = end;
                    parts.Add(number.ToString());
                    operand = true;
                    break;

                case SqlTokenKind.Symbol:
                    var symbol = text;
                    var next = token.End < expression.Length ? expression[token.End] : '\0';
                    if ((symbol is "<" && next is '=' or '>') || (symbol is ">" or "!" && next == '='))
                    {
                        symbol += next;
                        lexer.Position = token.End + 1;
                    }

                    if (symbol == "(")
                    {
                        depth++;
                        operand = false;
                    }
                    else if (symbol == ")")
                    {
                        if (--depth < 0)
                        {
                            return null;
                        }

                        operand = true;
                    }
                    else if (symbol is "=" or "<>" or "!=" or "<" or "<=" or ">" or ">=" or ",")
                    {
                        operand = false;
                        symbol = symbol == "!=" ? "<>" : symbol;
                    }
                    else if (symbol == "-" && !operand && char.IsAsciiDigit(next))
                    {
                        // A negative number.
                    }
                    else
                    {
                        return null;
                    }

                    parts.Add(symbol);
                    break;

                default:
                    return null;
            }
        }

        if (depth != 0 || parts.Count == 0 || lexer.Unterminated)
        {
            return null;
        }

        var result = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0 && parts[i] is not (")" or ",") && parts[i - 1] is not ("(" or "-"))
            {
                result.Append(' ');
            }

            result.Append(parts[i]);
        }

        return result.ToString();
    }

    private static string? Column(string name, IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(c => c.Equals(name, StringComparison.Ordinal))
        ?? columns.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string Unquote(string text)
    {
        var closing = text[0] == '[' ? "]" : text[0].ToString();
        return text[1..^1].Replace(closing + closing, closing, StringComparison.Ordinal);
    }

    // MySQL and MariaDB read a double-quoted name as a string unless ANSI_QUOTES is on.
    private static string Quote(string name, string targetDialect) => targetDialect switch
    {
        "sqlserver" => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]",
        "mysql" or "mariadb" => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`",
        _ => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"",
    };

    // The content is already escaped by doubled quotes, which every target reads the same way; backslashes were refused.
    private static string Literal(string content, string targetDialect) => (targetDialect == "sqlserver" ? "N'" : "'") + content + "'";
}
