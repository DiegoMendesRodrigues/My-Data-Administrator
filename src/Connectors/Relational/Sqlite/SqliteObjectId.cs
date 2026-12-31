using System.Diagnostics.CodeAnalysis;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Sqlite;

/// <summary>
/// Object IDs of the SQLite metadata tree: <c>kind/schema[/table]/name</c> with each part
/// URI-escaped, so names may contain any character.
/// </summary>
internal sealed record SqliteObjectId(DatabaseObjectKind Kind, string Schema, string? Table, string Name)
{
    public static SqliteObjectId ForSchema(string schema) => new(DatabaseObjectKind.Schema, schema, null, schema);

    public string Value => Kind switch
    {
        DatabaseObjectKind.Schema => Join("schema", Schema),
        DatabaseObjectKind.Column => Join("column", Schema, Table!, Name),
        _ => Join(KindName(Kind), Schema, Name),
    };

    public static bool TryParse(string? value, [NotNullWhen(true)] out SqliteObjectId? id)
    {
        id = null;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var parts = value.Split('/');
        string[] decoded;
        try
        {
            decoded = [.. parts.Select(Uri.UnescapeDataString)];
        }
        catch (UriFormatException)
        {
            return false;
        }

        id = (decoded[0], decoded.Length) switch
        {
            ("schema", 2) => ForSchema(decoded[1]),
            ("table", 3) => new(DatabaseObjectKind.Table, decoded[1], null, decoded[2]),
            ("view", 3) => new(DatabaseObjectKind.View, decoded[1], null, decoded[2]),
            ("index", 3) => new(DatabaseObjectKind.Index, decoded[1], null, decoded[2]),
            ("trigger", 3) => new(DatabaseObjectKind.Trigger, decoded[1], null, decoded[2]),
            ("constraint", 3) => new(DatabaseObjectKind.Constraint, decoded[1], null, decoded[2]),
            ("column", 4) => new(DatabaseObjectKind.Column, decoded[1], decoded[2], decoded[3]),
            _ => null,
        };
        return id is not null;
    }

    /// <summary>Quotes an identifier for SQL text (schema names cannot be parameters).</summary>
    public static string Quote(string identifier) => SqlIdentifier.DoubleQuoted(identifier);

    public static string KindName(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.Table => "table",
        DatabaseObjectKind.View => "view",
        DatabaseObjectKind.Index => "index",
        DatabaseObjectKind.Trigger => "trigger",
        DatabaseObjectKind.Column => "column",
        DatabaseObjectKind.Constraint => "constraint",
        _ => "schema",
    };

    private static string Join(params string[] parts) => string.Join('/', parts.Select(Uri.EscapeDataString));
}
