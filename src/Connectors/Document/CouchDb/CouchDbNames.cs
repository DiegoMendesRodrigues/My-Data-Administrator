using System.Text.RegularExpressions;

namespace MyDataAdministrator.Connectors.CouchDb;

/// <summary>
/// Names that go into a request path. A name of dots would be taken by the URL as "up one level" and reach another resource,
/// so every name a write uses is checked here.
/// </summary>
internal static partial class CouchDbNames
{
    private const string Design = "_design/";

    [GeneratedRegex(@"^[a-z][a-z0-9_$()+\-]{0,237}$")]
    private static partial Regex Database();

    public static bool IsDatabase(string? name) => name is not null && Database().IsMatch(name);

    /// <summary>A name usable as one path segment.</summary>
    public static bool IsSegment(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 512 && name is not ("." or "..") && !name.Contains('\0', StringComparison.Ordinal);

    /// <summary>The path of a document, or <c>null</c> for an id the server reserves or that is not safe.</summary>
    public static string? DocumentPath(string database, string id)
    {
        if (!IsDatabase(database) || string.IsNullOrEmpty(id))
        {
            return null;
        }

        var design = id.StartsWith(Design, StringComparison.Ordinal);
        var name = design ? id[Design.Length..] : id;
        if (!IsSegment(name) || (!design && name[0] == '_'))
        {
            return null;
        }

        return Uri.EscapeDataString(database) + "/" + (design ? Design : string.Empty) + Uri.EscapeDataString(name);
    }
}
