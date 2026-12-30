namespace MyDataAdministrator.Connectors.Relational.Access;

/// <summary>How MySQL and the servers that speak its protocol write texts and accounts.</summary>
internal static class MySqlText
{
    public static string Literal(string text, bool backslash) =>
        "'" + (backslash ? text.Replace("\\", "\\\\", StringComparison.Ordinal) : text).Replace("'", "''", StringComparison.Ordinal) + "'";

    public static string Account(string name, bool backslash)
    {
        var at = name.LastIndexOf('@');
        return at < 0 ? Literal(name, backslash) : Literal(name[..at], backslash) + "@" + Literal(name[(at + 1)..], backslash);
    }
}
