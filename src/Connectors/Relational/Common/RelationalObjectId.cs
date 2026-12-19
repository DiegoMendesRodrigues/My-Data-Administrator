using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// Stable object ID of the form <c>kind/part1/part2...</c>, each part URI-escaped, for example
/// <c>column/public/items/id</c>. Connectors decide what each part means.
/// </summary>
public sealed class RelationalObjectId
{
    private RelationalObjectId(DatabaseObjectKind kind, string[] parts)
    {
        Kind = kind;
        Parts = parts;
        Value = string.Join('/', [KindName(kind), .. parts.Select(Uri.EscapeDataString)]);
    }

    /// <summary>The object kind.</summary>
    public DatabaseObjectKind Kind { get; }

    /// <summary>The unescaped parts.</summary>
    public IReadOnlyList<string> Parts { get; }

    /// <summary>The ID as stored in <see cref="DatabaseObject.Id"/>.</summary>
    public string Value { get; }

    /// <summary>Creates an ID.</summary>
    public static RelationalObjectId Create(DatabaseObjectKind kind, params string[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Length == 0 || parts.Any(p => p is null))
        {
            throw new ArgumentException("An object ID needs at least one non-null part.", nameof(parts));
        }

        return new RelationalObjectId(kind, [.. parts]);
    }

    /// <summary>Parses an ID created by <see cref="Create"/>.</summary>
    public static bool TryParse(string? value, [NotNullWhen(true)] out RelationalObjectId? id)
    {
        id = null;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var segments = value.Split('/');
        if (segments.Length < 2
            || !Enum.TryParse<DatabaseObjectKind>(segments[0], ignoreCase: true, out var kind)
            || KindName(kind) != segments[0])
        {
            return false;
        }

        var parts = new string[segments.Length - 1];
        for (var i = 0; i < parts.Length; i++)
        {
            if (segments[i + 1].Contains('\0', StringComparison.Ordinal))
            {
                return false;
            }

            parts[i] = Uri.UnescapeDataString(segments[i + 1]);
            if (parts[i].Contains('\0', StringComparison.Ordinal))
            {
                return false;
            }
        }

        id = new RelationalObjectId(kind, parts);
        return true;
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    private static string KindName(DatabaseObjectKind kind) => kind.ToString().ToLowerInvariant();
}
