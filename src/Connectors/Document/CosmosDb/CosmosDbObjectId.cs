namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>Object IDs of the explorer: <c>catalog/database</c> and <c>table/database/container</c>, parts percent-encoded.</summary>
internal static class CosmosDbObjectId
{
    public static string Database(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Container(string database, string name) => "table/" + Uri.EscapeDataString(database) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseDatabase(string? id, out string database)
    {
        database = string.Empty;
        var parts = id?.Split('/');
        if (parts is not ["catalog", var d] || d.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(d);
        return true;
    }

    public static bool TryParseContainer(string? id, out string database, out string container)
    {
        database = container = string.Empty;
        var parts = id?.Split('/');
        if (parts is not ["table", var d, var c] || d.Length == 0 || c.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(d);
        container = Uri.UnescapeDataString(c);
        return true;
    }

    /// <summary>A property reference that is safe for any name: <c>c["name"]</c>.</summary>
    public static string Property(string name) => "c[\"" + name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"]";
}
