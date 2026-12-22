using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Turns JSON results into columns and values; objects and arrays inside a field are shown as JSON text.</summary>
public static class JsonTable
{
    /// <summary>One column per field when every result is an object; otherwise one column named <c>value</c> (<c>SELECT VALUE</c>, <c>SELECT RAW</c>).</summary>
    /// <param name="results">Results read.</param>
    /// <param name="idField">Field shown first when it exists.</param>
    public static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(IReadOnlyList<JsonElement> results, string idField)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (results.Count > 0 && results.All(r => r.ValueKind == JsonValueKind.Object))
        {
            return TabulateObjects(results, idField);
        }

        var fractional = results.Any(IsFractional);
        var values = results.Select(r => (IReadOnlyList<object?>)new[] { ToClr(r, fractional) }).ToList();
        var types = values.Select(v => v[0]?.GetType()).Distinct().ToList();
        var clr = types is [{ } single] ? single : typeof(string);
        if (clr == typeof(string))
        {
            values = [.. values.Select(v => (IReadOnlyList<object?>)new[] { v[0] is null ? null : Convert.ToString(v[0], CultureInfo.InvariantCulture) })];
        }

        return ([new ColumnDefinition("value", results.Count == 0 ? "null" : TypeName(results[0]), clr, true)], values);
    }

    /// <summary>One column per top-level field; anything that is not an object is left out.</summary>
    /// <param name="documents">Documents read.</param>
    /// <param name="idField">Field shown first when it exists.</param>
    public static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) TabulateObjects(IReadOnlyList<JsonElement> documents, string idField)
    {
        ArgumentNullException.ThrowIfNull(documents);
        JsonElement[] objects = [.. documents.Where(d => d.ValueKind == JsonValueKind.Object)];
        var fractional = objects.SelectMany(d => d.EnumerateObject()).Where(p => IsFractional(p.Value)).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        return DocumentTable.Tabulate(
            objects,
            d => d.EnumerateObject().Select(p => (p.Name, (p.Value, Fractional: fractional.Contains(p.Name)))),
            v => ToClr(v.Value, v.Fractional),
            v => TypeName(v.Value),
            idField);
    }

    private static bool IsFractional(JsonElement value) => value.ValueKind == JsonValueKind.Number && !value.TryGetInt64(out _);

    // A column of integers stays exact (a double loses digits above 2^53); with one fraction in it, the whole column is double.
    private static object? ToClr(JsonElement value, bool fractional) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when !fractional => value.GetInt64(),
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    private static string TypeName(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => value.TryGetInt64(out _) ? "int64" : "double",
        JsonValueKind.True or JsonValueKind.False => "bool",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        _ => "null",
    };
}
