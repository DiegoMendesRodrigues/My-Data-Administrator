using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>
/// What can go after <c>EXPLAIN</c>. The text must start with a statement that can be planned, because an option in front of
/// it (<c>ANALYZE DELETE</c>, <c>(ANALYZE) DELETE</c>) would make the server run it.
/// </summary>
internal static class PlannableStatement
{
    private static readonly HashSet<string> Starts = new(StringComparer.OrdinalIgnoreCase) { "SELECT", "WITH", "VALUES", "TABLE", "INSERT", "UPDATE", "DELETE", "REPLACE", "MERGE" };

    public static Error Refused { get; } = Error.Validation(
        "monitor.plan_not_plannable", "Only SELECT, WITH, VALUES, TABLE, INSERT, UPDATE, DELETE, REPLACE and MERGE can be explained.");

    public static bool Accepts(string text)
    {
        var start = text.AsSpan().TrimStart("( \t\r\n");
        var length = 0;
        while (length < start.Length && (char.IsLetterOrDigit(start[length]) || start[length] == '_'))
        {
            length++;
        }

        return Starts.Contains(start[..length].ToString());
    }
}
