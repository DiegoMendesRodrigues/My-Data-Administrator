namespace MyDataAdministrator.Application.Common;

/// <summary>The name a person reads out of the id of an object (<c>table/schema/name</c>, with each part escaped).</summary>
internal static class ObjectNames
{
    /// <summary>The parts after the kind, unescaped and joined with a dot; the id itself when it has a single part.</summary>
    public static string Of(string objectId)
    {
        var parts = objectId.Split('/');
        return parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : objectId;
    }
}
