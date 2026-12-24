using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>Reads <c>EXPLAIN QUERY PLAN</c> of SQLite: rows of id, parent and a sentence. It gives no rows or cost.</summary>
internal static partial class SqlitePlanReader
{
    public static PlanNode? Read(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        var id = Index(columns, "id");
        var parent = Index(columns, "parent");
        var detail = Index(columns, "detail");
        if (id < 0 || parent < 0 || detail < 0 || rows.Count > JsonPlanReader.MaxNodes)
        {
            return null;
        }

        var children = new Dictionary<string, List<PlanNode>>(StringComparer.Ordinal) { ["0"] = [] };
        foreach (var row in rows)
        {
            if (row[id] is not { } key || row[parent] is not { } above || row[detail] is not { } text
                || !children.TryGetValue(above, out var siblings) || children.ContainsKey(key))
            {
                return null;
            }

            var own = children[key] = [];
            var access = Access().Match(text);
            siblings.Add(new PlanNode(
                text,
                access.Success ? access.Groups["table"].Value : null,
                access.Success && access.Groups["index"].Success ? access.Groups["index"].Value : null,
                null,
                null,
                [],
                own));
        }

        return new PlanNode("QUERY PLAN", null, null, null, null, [], children["0"]);
    }

    private static int Index(IReadOnlyList<string> columns, string name)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"^(SCAN|SEARCH) (TABLE )?(?<table>[^\s(]+)( AS \S+)?( USING( COVERING)? INDEX (?<index>[^\s(]+))?")]
    private static partial Regex Access();
}
