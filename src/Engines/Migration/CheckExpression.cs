using System.Text;

namespace MyDataAdministrator.Engines.Migration;

/// <summary>
/// The text of a check without case (outside quotes), spaces, quotes of names and parentheses that change nothing. The ones that do
/// change the rule stay: <c>(a OR b) AND c</c> is not <c>a OR (b AND c)</c>. When in doubt a pair is kept, which at most shows a
/// difference that does not exist, never hides one.
/// </summary>
internal static class CheckExpression
{
    private const int MaxDepth = 200;
    private const int Boundary = 0;
    private const int Or = 1;
    private const int And = 2;
    private const int Not = 3;
    private const int Comparison = 4;
    private const int Sum = 5;
    private const int Product = 6;
    private const int Sign = 7;
    private const int Operand = 9;

    public static string Canonical(string expression)
    {
        var tokens = Tokens(expression);
        var depth = 0;
        var deepest = 0;
        foreach (var token in tokens)
        {
            depth += token switch { "(" => 1, ")" => -1, _ => 0 };
            deepest = Math.Max(deepest, depth);
            if (depth < 0)
            {
                break;
            }
        }

        // Not balanced, or nested beyond what anyone writes: compared as it is.
        if (depth != 0 || deepest > MaxDepth)
        {
            return string.Join(' ', tokens);
        }

        var position = 0;
        return string.Join(' ', Group(tokens, ref position));
    }

    private static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        for (var i = 0; i < text.Length;)
        {
            var ch = text[i];
            if (char.IsWhiteSpace(ch) || ch is '[' or ']' or '"' or '`')
            {
                i++;
                continue;
            }

            var start = i;
            if (ch == '\'')
            {
                for (i++; i < text.Length; i++)
                {
                    if (text[i] == '\'' && (i + 1 >= text.Length || text[i + 1] != '\''))
                    {
                        break;
                    }

                    if (text[i] == '\'')
                    {
                        i++;
                    }
                }

                i = Math.Min(i + 1, text.Length);
                tokens.Add(text[start..i]);
                continue;
            }

            if (IsWord(ch))
            {
                // A quoted name is written with or without its quotes, also inside "schema"."name".
                var word = new StringBuilder();
                for (; i < text.Length && (IsWord(text[i]) || text[i] is '[' or ']' or '"' or '`'); i++)
                {
                    if (IsWord(text[i]))
                    {
                        word.Append(char.ToLowerInvariant(text[i]));
                    }
                }

                tokens.Add(word.ToString());
                continue;
            }

            i += i + 1 < text.Length && text.Substring(i, 2) is "<=" or ">=" or "<>" or "!=" or "||" ? 2 : 1;
            tokens.Add(text[start..i]);
        }

        return tokens;
    }

    private static bool IsWord(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '.' or '$' or '@' or '#';

    // Reads up to the parenthesis that closes the group, or to the end.
    private static List<string> Group(List<string> tokens, ref int position)
    {
        var items = new List<string>();
        while (position < tokens.Count && tokens[position] != ")")
        {
            var token = tokens[position++];
            if (token != "(")
            {
                items.Add(token);
                continue;
            }

            var inner = Group(tokens, ref position);
            position++;
            var left = items.Count == 0 ? Boundary : Strength(items, items.Count - 1);
            var right = Right(tokens, position);
            if (IsRedundant(inner, left, right))
            {
                items.AddRange(inner);
            }
            else
            {
                // One item, so that what is inside is not taken for an operator of this level.
                items.Add("(" + string.Join(' ', inner) + ")");
            }
        }

        return items;
    }

    private static bool IsRedundant(List<string> inner, int left, int right)
    {
        // The arguments of a function, a list of values, or nothing.
        if (left == Operand || inner.Count == 0 || inner.Contains(","))
        {
            return false;
        }

        var weakest = Enumerable.Range(0, inner.Count).Min(i => Strength(inner, i));
        return weakest > Math.Max(left, right)
            || (weakest is Or or And && weakest >= Math.Max(left, right))
            || (weakest == right && left < weakest && weakest is Sum or Product)
            || (left == Boundary && right == Boundary);
    }

    private static int Right(List<string> tokens, int position)
    {
        if (position >= tokens.Count || tokens[position] is ")" or ",")
        {
            return Boundary;
        }

        // "x NOT LIKE y": here NOT belongs to the comparison.
        return tokens[position] == "not" ? Comparison : Strength(["x", tokens[position]], 1);
    }

    private static bool Operator(string token) => token.Length > 0 && !IsWord(token[0]) && token[0] is not ('\'' or '(');

    private static bool IsOperand(string item) => !Operator(item) && item is not (
        "," or "case" or "when" or "then" or "else" or "end" or "or" or "and" or "not" or "like" or "ilike" or "in" or "is" or "between"
        or "similar" or "regexp" or "rlike" or "glob" or "escape");

    // How strongly the item holds its neighbours; an operand holds nothing apart.
    private static int Strength(List<string> items, int index)
    {
        var item = items[index];
        var afterOperand = index > 0 && IsOperand(items[index - 1]);
        return item switch
        {
            "," or "case" or "when" or "then" or "else" or "end" => Boundary,
            "or" => Or,
            "and" => And,
            "not" => afterOperand || (index > 0 && items[index - 1] == "is") ? Comparison : Not,
            "like" or "ilike" or "in" or "is" or "between" or "similar" or "regexp" or "rlike" or "glob" or "escape"
                or "=" or "<" or ">" or "<=" or ">=" or "<>" or "!=" => Comparison,
            "+" or "-" => afterOperand ? Sum : Sign,
            "*" or "/" or "%" => Product,
            _ => Operator(item) ? Sum : Operand,
        };
    }
}
