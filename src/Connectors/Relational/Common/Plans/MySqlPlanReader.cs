using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>
/// Reads <c>EXPLAIN FORMAT=JSON</c> of MySQL (format version 1) and MariaDB. The document is not a list of steps: tables and
/// operations are named properties, and the other containers only group them.
/// </summary>
internal static class MySqlPlanReader
{
    private static readonly HashSet<string> Operations = new(StringComparer.Ordinal)
    {
        "query_block", "nested_loop", "ordering_operation", "grouping_operation", "duplicates_removal", "union_result", "windowing",
        "filesort", "temporary_table", "read_sorted_file", "block-nl-join", "materialized", "materialized_from_subquery", "buffer_result",
    };

    public static PlanNode? Read(string text)
    {
        using var document = JsonPlanReader.Parse(text);
        if (document?.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("query_block", out var block))
        {
            return null;
        }

        var budget = JsonPlanReader.MaxNodes;
        var failed = false;
        var node = Step("query_block", block, ref budget, ref failed);
        return failed ? null : node;
    }

    private static PlanNode Step(string name, JsonElement element, ref int budget, ref bool failed)
    {
        failed |= --budget < 0;
        var children = new List<PlanNode>();
        Collect(element, children, ref budget, ref failed);
        var cost = element.ValueKind == JsonValueKind.Object ? CostOf(element) : null;
        IReadOnlyList<PlanDetail> details = element.ValueKind == JsonValueKind.Object ? JsonPlanReader.Details(element, "cost") : [];
        return new PlanNode(name, null, null, null, cost, details, children)
        {
            ActualMilliseconds = element.ValueKind == JsonValueKind.Object ? MillisecondsPerRun(element) : null,
        };
    }

    private static PlanNode Table(JsonElement element, ref int budget, ref bool failed)
    {
        failed |= --budget < 0;
        var children = new List<PlanNode>();
        Collect(element, children, ref budget, ref failed);
        var access = JsonPlanReader.String(element, "access_type");
        var rows = JsonPlanReader.Number(element, "rows_examined_per_scan") ?? JsonPlanReader.Number(element, "rows");

        // A table without access or rows is a note ("No tables used"); one with access must say how many rows.
        failed |= access is not null && rows is null && JsonPlanReader.String(element, "message") is null;
        return new PlanNode(
            access is null ? "table" : $"table ({access})",
            JsonPlanReader.String(element, "table_name"),
            JsonPlanReader.String(element, "key"),
            rows,
            CostOf(element),
            JsonPlanReader.Details(element, "table_name", "access_type", "key", "rows", "rows_examined_per_scan", "cost", "r_rows", "r_loops", "r_total_time_ms"),
            children)
        {
            // Only MariaDB ANALYZE writes these.
            ActualRows = JsonPlanReader.Number(element, "r_rows"),
            ActualMilliseconds = MillisecondsPerRun(element),
            Loops = JsonPlanReader.Number(element, "r_loops"),
        };
    }

    private static void Collect(JsonElement element, List<PlanNode> into, ref int budget, ref bool failed)
    {
        if (failed)
        {
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Collect(item, into, ref budget, ref failed);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name == "cost_info" || property.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                {
                    continue;
                }

                if (property.Name == "table" && property.Value.ValueKind == JsonValueKind.Object)
                {
                    into.Add(Table(property.Value, ref budget, ref failed));
                }
                else if (Operations.Contains(property.Name))
                {
                    into.Add(Step(property.Name, property.Value, ref budget, ref failed));
                }
                else
                {
                    Collect(property.Value, into, ref budget, ref failed);
                }
            }
        }
    }

    // MariaDB writes the total of all runs; newer versions split the one of a table in two.
    private static double? MillisecondsPerRun(JsonElement element)
    {
        var total = JsonPlanReader.Number(element, "r_total_time_ms")
            ?? JsonPlanReader.Number(element, "r_table_time_ms") + (JsonPlanReader.Number(element, "r_other_time_ms") ?? 0);
        return total / Math.Max(1, JsonPlanReader.Number(element, "r_loops") ?? JsonPlanReader.Number(element, "loops") ?? 1);
    }

    // MySQL keeps the cost apart, as text; MariaDB writes a number.
    private static double? CostOf(JsonElement element) =>
        element.TryGetProperty("cost_info", out var info) && info.ValueKind == JsonValueKind.Object
            ? JsonPlanReader.Number(info, "query_cost") ?? JsonPlanReader.Number(info, "prefix_cost") ?? JsonPlanReader.Number(info, "sort_cost")
            : JsonPlanReader.Number(element, "cost");
}
