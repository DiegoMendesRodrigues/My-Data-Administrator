namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>Parentheses around an expression read from a catalog, which change nothing.</summary>
public static class SqlParentheses
{
    /// <summary>Drops the pairs that surround the whole text: <c>((0))</c> is <c>0</c>, and <c>(a) + (b)</c> stays.</summary>
    /// <param name="text">Expression, already trimmed.</param>
    public static string StripOuter(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        while (text.Length > 1 && text[0] == '(' && text[^1] == ')' && Balanced(text[1..^1]))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    private static bool Balanced(string text)
    {
        var depth = 0;
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '\'')
            {
                quoted = !quoted;
            }
            else if (!quoted && ch == '(')
            {
                depth++;
            }
            else if (!quoted && ch == ')' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0 && !quoted;
    }
}
