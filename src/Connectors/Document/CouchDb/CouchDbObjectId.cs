namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>Object IDs of the explorer: <c>table/db</c> for a database (its documents), parts percent-encoded.</summary>
internal static class CouchDbObjectId
{
    public static string Database(string name) => "table/" + Uri.EscapeDataString(name);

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
