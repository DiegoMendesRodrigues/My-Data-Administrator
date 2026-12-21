using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.MongoDb;

/// <summary>Object IDs of the explorer: <c>catalog/db</c> and <c>table/db/collection</c>, parts percent-encoded.</summary>
internal static class MongoDbObjectId
{
    public static string Database(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Collection(string database, string name) =>
        "table/" + Uri.EscapeDataString(database) + "/" + Uri.EscapeDataString(name);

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

    public static DatabaseObjectKind? KindOf(string id) => id.Split('/')[0] switch
    {
        "catalog" => DatabaseObjectKind.Catalog,
        "table" => DatabaseObjectKind.Table,
        _ => null,
    };
}
