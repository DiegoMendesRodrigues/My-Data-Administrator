namespace MyDataAdministrator.Connectors.Common;

/// <summary>Object IDs of the explorer, <c>kind/part/...</c> with each part percent-encoded. An empty part makes the ID invalid.</summary>
public static class ObjectPath
{
    /// <summary>Reads an ID of <paramref name="kind"/> with one part.</summary>
    public static bool TryParse(string? id, string kind, out string first)
    {
        var parts = Parts(id, kind, 1);
        first = parts?[0] ?? string.Empty;
        return parts is not null;
    }

    /// <summary>Reads an ID of <paramref name="kind"/> with two parts.</summary>
    public static bool TryParse(string? id, string kind, out string first, out string second)
    {
        var parts = Parts(id, kind, 2);
        (first, second) = parts is null ? (string.Empty, string.Empty) : (parts[0], parts[1]);
        return parts is not null;
    }

    /// <summary>Reads an ID of <paramref name="kind"/> with three parts.</summary>
    public static bool TryParse(string? id, string kind, out string first, out string second, out string third)
    {
        var parts = Parts(id, kind, 3);
        (first, second, third) = parts is null ? (string.Empty, string.Empty, string.Empty) : (parts[0], parts[1], parts[2]);
        return parts is not null;
    }

    private static string[]? Parts(string? id, string kind, int count)
    {
        var parts = id?.Split('/');
        return parts is not null && parts.Length == count + 1 && parts[0] == kind && parts.Skip(1).All(p => p.Length > 0)
            ? [.. parts.Skip(1).Select(Uri.UnescapeDataString)]
            : null;
    }
}
