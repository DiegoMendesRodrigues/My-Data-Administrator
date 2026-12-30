namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>Object IDs of the explorer: <c>catalog/db</c> and <c>table/db/collection</c>, parts percent-encoded.</summary>
internal static class MongoDbObjectId
{
    public static string Database(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Collection(string database, string name) =>
        "table/" + Uri.EscapeDataString(database) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseIndex(string id, out string database, out string collection, out string index)
    {
        database = collection = index = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["table", var db, var coll, "index", var name] || db.Length == 0 || coll.Length == 0 || name.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(db);
        collection = Uri.UnescapeDataString(coll);
        index = Uri.UnescapeDataString(name);
        return true;
    }

    public static bool TryParseDatabase(string id, out string database)
    {
        database = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["catalog", var db] || db.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(db);
        return true;
    }

    public static bool TryParseCollection(string id, out string database, out string collection)
    {
        database = collection = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["table", var db, var coll] || db.Length == 0 || coll.Length == 0)
        {
            return false;
        }

        database = Uri.UnescapeDataString(db);
        collection = Uri.UnescapeDataString(coll);
        return true;
    }
}
