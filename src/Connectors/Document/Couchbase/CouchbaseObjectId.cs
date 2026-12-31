using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Object IDs of the explorer: <c>catalog/bucket</c>, <c>schema/bucket/scope</c> and <c>table/bucket/scope/collection</c>, parts percent-encoded.</summary>
internal static class CouchbaseObjectId
{
    public static string Bucket(string name) => "catalog/" + Uri.EscapeDataString(name);

    public static string Scope(string bucket, string scope) => "schema/" + Uri.EscapeDataString(bucket) + "/" + Uri.EscapeDataString(scope);

    public static string Collection(string bucket, string scope, string name) =>
        "table/" + Uri.EscapeDataString(bucket) + "/" + Uri.EscapeDataString(scope) + "/" + Uri.EscapeDataString(name);

    public static bool TryParseBucket(string id, out string bucket) =>
        ObjectPath.TryParse(id, "catalog", out bucket);

    public static bool TryParseScope(string id, out string bucket, out string scope) =>
        ObjectPath.TryParse(id, "schema", out bucket, out scope);

    public static bool TryParseCollection(string id, out string bucket, out string scope, out string collection) =>
        ObjectPath.TryParse(id, "table", out bucket, out scope, out collection);

    /// <summary>The keyspace of a collection as SQL++ writes it: <c>`bucket`.`scope`.`collection`</c>.</summary>
    public static string Keyspace(string bucket, string scope, string collection) =>
        $"{Quote(bucket)}.{Quote(scope)}.{Quote(collection)}";

    public static string Quote(string identifier) => "`" + identifier.Replace("`", "``", StringComparison.Ordinal) + "`";
}
