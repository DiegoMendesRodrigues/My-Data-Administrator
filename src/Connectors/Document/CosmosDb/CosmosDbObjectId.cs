using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.CosmosDb;

/// <summary>Object IDs of the explorer: <c>catalog/database</c> and <c>table/database/container</c>, parts percent-encoded.</summary>
internal static class CosmosDbObjectId
{
    public static string Database(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Container(string database, string name) => "table/" + Uri.EscapeDataString(database) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseDatabase(string? id, out string database) =>
        ObjectPath.TryParse(id, "catalog", out database);

    public static bool TryParseContainer(string? id, out string database, out string container) =>
        ObjectPath.TryParse(id, "table", out database, out container);

    /// <summary>A property reference that is safe for any name: <c>c["name"]</c>.</summary>
    public static string Property(string name) => "c[\"" + name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"]";
}
