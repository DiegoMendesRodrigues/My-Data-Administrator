using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>Object IDs of the explorer: <c>catalog/ks</c>, <c>table/ks/name</c> and <c>view/ks/name</c>, parts percent-encoded.</summary>
internal static class CassandraObjectId
{
    public static string Keyspace(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Table(string keyspace, string name) => "table/" + Uri.EscapeDataString(keyspace) + "/" + Uri.EscapeDataString(name);

    public static string View(string keyspace, string name) => "view/" + Uri.EscapeDataString(keyspace) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseKeyspace(string id, out string keyspace)
    {
        keyspace = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["catalog", var ks] || ks.Length == 0)
        {
            return false;
        }

        keyspace = Uri.UnescapeDataString(ks);
        return true;
    }

    /// <summary>Parses a table or a view.</summary>
    public static bool TryParseRelation(string id, out DatabaseObjectKind kind, out string keyspace, out string name)
    {
        kind = DatabaseObjectKind.Table;
        keyspace = name = string.Empty;
        var parts = id.Split('/');
        if (parts is not [var k and ("table" or "view"), var ks, var n] || ks.Length == 0 || n.Length == 0)
        {
            return false;
        }

        kind = k == "table" ? DatabaseObjectKind.Table : DatabaseObjectKind.MaterializedView;
        keyspace = Uri.UnescapeDataString(ks);
        name = Uri.UnescapeDataString(n);
        return true;
    }
}
