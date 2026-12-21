namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Object IDs of the explorer: <c>catalog/bucket</c>, <c>schema/bucket/scope</c> and <c>table/bucket/scope/collection</c>, parts percent-encoded.</summary>
internal static class CouchbaseObjectId
{
    public static string Bucket(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Scope(string bucket, string scope) => "schema/" + Uri.EscapeDataString(bucket) + "/" + Uri.EscapeDataString(scope);

    public static string Collection(string bucket, string scope, string name) =>
        "table/" + Uri.EscapeDataString(bucket) + "/" + Uri.EscapeDataString(scope) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseBucket(string id, out string bucket)
    {
        bucket = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["catalog", var b] || b.Length == 0)
        {
            return false;
        }

        bucket = Uri.UnescapeDataString(b);
        return true;
    }

    public static bool TryParseScope(string id, out string bucket, out string scope)
    {
        bucket = scope = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["schema", var b, var s] || b.Length == 0 || s.Length == 0)
        {
            return false;
        }

        bucket = Uri.UnescapeDataString(b);
        scope = Uri.UnescapeDataString(s);
        return true;
    }

    public static bool TryParseCollection(string id, out string bucket, out string scope, out string collection)
    {
        bucket = scope = collection = string.Empty;
        var parts = id.Split('/');
        if (parts is not ["table", var b, var s, var c] || b.Length == 0 || s.Length == 0 || c.Length == 0)
        {
            return false;
        }

        bucket = Uri.UnescapeDataString(b);
        scope = Uri.UnescapeDataString(s);
        collection = Uri.UnescapeDataString(c);
        return true;
    }

    /// <summary>The keyspace of a collection as SQL++ writes it: <c>`bucket`.`scope`.`collection`</c>.</summary>
    public static string Keyspace(string bucket, string scope, string collection) =>
        $"{Quote(bucket)}.{Quote(scope)}.{Quote(collection)}";

    public static string Quote(string identifier) => "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`";
}
