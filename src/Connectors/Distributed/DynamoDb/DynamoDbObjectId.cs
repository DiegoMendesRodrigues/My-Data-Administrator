using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>Object IDs of the explorer: <c>table/name</c>, with the name percent-encoded.</summary>
internal static class DynamoDbObjectId
{
    public static string Table(string name) => "table/" + Uri.EscapeDataString(name);

    public static bool TryParseTable(string? id, out string name) =>
        ObjectPath.TryParse(id, "table", out name);

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
