namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>Object IDs of the explorer: <c>table/db</c> for a database (its documents), parts percent-encoded.</summary>
internal static class CouchDbObjectId
{
    public static string Database(string name) => "table/" + Uri.EscapeDataString(name);

    public static string Child(string databaseId, string kind, string name) => databaseId + "/" + kind + "/" + Uri.EscapeDataString(name);

    public static bool TryParseChild(string id, string kind, out string database, out string name)
    {
        database = name = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["table", var db, var found, var child] || found != kind || db.Length == 0 || child.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(db);
        name = Uri.UnescapeDataString(child);
        return true;
    }

    public static bool TryParseDatabase(string id, out string database)
    {
        database = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["table", var db] || db.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(db);
        return true;
    }
}
