namespace MyDataAdministrator.Connectors.Redis;

/// <summary>Object IDs of the explorer: <c>catalog/N</c> (database N) and <c>table/N</c> (its keys).</summary>
internal static class RedisObjectId
{
    public static string Database(int number) => $"catalog/{number}";

    public static string Keys(int number) => $"table/{number}";

    public static bool TryParseDatabase(string id, out int number) => TryParse(id, "catalog", out number);

    public static bool TryParseKeys(string id, out int number) => TryParse(id, "table", out number);

    private static bool TryParse(string id, string kind, out int number)
    {
        number = 0;
        var parts = id.Split('/');
        return parts is [var k, var n] && k == kind
            && int.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number) && number <= 255;
    }
}
