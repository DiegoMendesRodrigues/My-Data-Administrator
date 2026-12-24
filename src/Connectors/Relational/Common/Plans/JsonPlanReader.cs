using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>Reads the JSON plans of PostgreSQL and DuckDB.</summary>
internal static class JsonPlanReader
{
    public const int MaxNodes = 2_000;

    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 256 };

    public static JsonDocument? Parse(string text)
    {
        try
        {
            return JsonDocument.Parse(text, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static PlanNode? PostgreSql(string text)
    {
        using var document = Parse(text);
        if (document?.RootElement is not { ValueKind: JsonValueKind.Array } root || root.GetArrayLength() == 0
            || root[0].ValueKind != JsonValueKind.Object || !root[0].TryGetProperty("Plan", out var plan))
        {
            return null;
        }

        var budget = MaxNodes;
        return Node(plan, ref budget);

        static PlanNode? Node(JsonElement element, ref int budget)
        {
            if (element.ValueKind != JsonValueKind.Object || --budget < 0
                || String(element, "Node Type") is not { } type || Number(element, "Plan Rows") is not { } rows)
            {
                return null;
            }

            var children = new List<PlanNode>();
            if (element.TryGetProperty("Plans", out var plans) && plans.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in plans.EnumerateArray())
                {
                    if (Node(child, ref budget) is not { } read)
                    {
                        return null;
                    }

                    children.Add(read);
                }
            }

            var join = String(element, "Join Type");
            return new PlanNode(
                join is null ? type : $"{type} ({join})",
                String(element, "Relation Name") ?? String(element, "CTE Name") ?? String(element, "Function Name"),
                String(element, "Index Name"),
                rows,
                Number(element, "Total Cost"),
                Details(element, "Node Type", "Plans", "Plan Rows", "Total Cost", "Relation Name", "Index Name", "Join Type"),
                children);
        }
    }

    public static PlanNode? DuckDb(string text)
    {
        using var document = Parse(text);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
        {
            if (root.GetArrayLength() != 1)
            {
                return null;
            }

            root = root[0];
        }

        var budget = MaxNodes;
        return Node(root, ref budget);

        static PlanNode? Node(JsonElement element, ref int budget)
        {
            if (element.ValueKind != JsonValueKind.Object || --budget < 0 || String(element, "name") is not { } name
                || !element.TryGetProperty("children", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var children = new List<PlanNode>();
            foreach (var child in list.EnumerateArray())
            {
                if (Node(child, ref budget) is not { } read)
                {
                    return null;
                }

                children.Add(read);
            }

            var info = element.TryGetProperty("extra_info", out var extra) && extra.ValueKind == JsonValueKind.Object ? extra : default;
            var known = info.ValueKind == JsonValueKind.Object;
            return new PlanNode(
                name.Trim(),
                known ? String(info, "Table") : null,
                null,
                known ? Number(info, "Estimated Cardinality") : null,
                null,
                known ? Details(info, "Table", "Estimated Cardinality") : [],
                children);
        }
    }

    public static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // Some servers write numbers as text ("query_cost": "1.25").
    public static double? Number(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        return value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>The plain values and lists of a step, except the ones shown elsewhere.</summary>
    public static IReadOnlyList<PlanDetail> Details(JsonElement element, params string[] skip)
    {
        var details = new List<PlanDetail>();
        foreach (var property in element.EnumerateObject())
        {
            if (skip.Contains(property.Name, StringComparer.Ordinal))
            {
                continue;
            }

            var value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => property.Value.GetRawText(),
                JsonValueKind.Array when property.Value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String) =>
                    string.Join(", ", property.Value.EnumerateArray().Select(v => v.GetString())),
                _ => null,
            };
            if (!string.IsNullOrEmpty(value))
            {
                details.Add(new PlanDetail(property.Name, value));
            }
        }

        return details;
    }
}
