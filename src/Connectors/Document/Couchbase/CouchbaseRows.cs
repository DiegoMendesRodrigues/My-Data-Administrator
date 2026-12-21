using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>Turns JSON rows into columns and values: top-level fields in order of first appearance, objects and arrays as JSON text.</summary>
internal static class CouchbaseRows
{
    /// <summary>Columns are the fields in order of first appearance (<c>_id</c> first); a field with mixed types is shown as text.</summary>
    internal static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<JsonElement> documents)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in documents.Where(d => d.ValueKind == JsonValueKind.Object))
        {
            foreach (var property in document.EnumerateObject())
            {
                if (seen.Add(property.Name))
                {
                    names.Add(property.Name);
                }
            }
        }

        names.Sort((a, b) => a == "_id" ? -1 : b == "_id" ? 1 : 0);
        var index = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<object?>>(documents.Count);
        var types = new HashSet<Type>?[names.Count];
        var jsonTypes = new string?[names.Count];
        foreach (var document in documents.Where(d => d.ValueKind == JsonValueKind.Object))
        {
            var row = new object?[names.Count];
            foreach (var property in document.EnumerateObject())
            {
                var i = index[property.Name];
                var value = ToClr(property.Value);
                row[i] = value;
                if (value is not null)
                {
                    (types[i] ??= []).Add(value.GetType());
                    var name = TypeName(property.Value);
                    jsonTypes[i] = jsonTypes[i] is null || jsonTypes[i] == name ? name : "mixed";
                }
            }

            rows.Add(row);
        }

        var columns = new List<ColumnDefinition>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var single = types[i] is { Count: 1 } set ? set.First() : null;
            if (types[i] is { Count: > 1 })
            {
                foreach (var row in rows)
                {
                    ((object?[])row)[i] = row[i] is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : row[i]?.ToString();
                }
            }

            columns.Add(new ColumnDefinition(names[i], jsonTypes[i] ?? "null", single ?? typeof(string), true));
        }

        return (columns, rows);
    }

    internal static object? ToClr(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var l) ? l : value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    internal static string TypeName(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => value.TryGetInt64(out _) ? "int64" : "double",
        JsonValueKind.True or JsonValueKind.False => "bool",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        _ => "null",
    };
}
