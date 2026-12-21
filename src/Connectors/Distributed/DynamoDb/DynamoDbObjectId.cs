namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>Object IDs of the explorer: <c>table/name</c>, with the name percent-encoded.</summary>
internal static class DynamoDbObjectId
{
    public static string Table(string name) => "table/" + Uri.EscapeDataString(name);

    public static bool TryParseTable(string? id, out string name)
    {
        name = string.Empty;
        var parts = id?.Split('/');
        if (parts is not ["table", var encoded] || encoded.Length == 0)
        {
            return false;
        }

        name = Uri.UnescapeDataString(encoded);
        return true;
    }

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
