using System.Globalization;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>
/// Reads the text tree of <c>EXPLAIN ANALYZE</c> of MySQL: each step is a line starting with <c>-&gt;</c>, and its depth is
/// its indentation. A line the reader does not understand means no tree at all.
/// </summary>
internal static partial class MySqlTreeReader
{
    public static PlanNode? Read(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var open = new List<(int Indent, List<PlanNode> Children)>();
        var steps = new List<(int Indent, string Line)>();
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("->", StringComparison.Ordinal))
            {
                steps.Add((line.Length - trimmed.Length, trimmed[2..].Trim()));
            }
            else if (trimmed.Length > 0)
            {
                return null;
            }
        }

        // A tree without a single measure is not the answer of EXPLAIN ANALYZE.
        if (steps.Count is 0 or > JsonPlanReader.MaxNodes
            || !steps.Any(s => s.Line.Contains("(actual time=", StringComparison.Ordinal) || s.Line.Contains("(never executed)", StringComparison.Ordinal)))
        {
            return null;
        }

        // From the last line up, every line already read with a deeper indentation is a child of the current one.
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var (indent, line) = steps[i];
            var children = new List<PlanNode>();
            while (open.Count > 0 && open[^1].Indent > indent)
            {
                children.AddRange(open[^1].Children);
                open.RemoveAt(open.Count - 1);
            }

            var node = Node(line, children);
            if (open.Count > 0 && open[^1].Indent == indent)
            {
                open[^1].Children.Insert(0, node);
            }
            else
            {
                open.Add((indent, [node]));
            }
        }

        return open is [{ Children: [var root] }] ? root : null;
    }

    private static PlanNode Node(string line, IReadOnlyList<PlanNode> children)
    {
        var numbers = Numbers().Match(line);
        var operation = numbers.Success ? line[..numbers.Index].Trim() : line;
        var table = Table().Match(operation);
        return new PlanNode(
            operation,
            table.Success ? table.Groups["table"].Value : null,
            table.Success && table.Groups["index"].Success ? table.Groups["index"].Value : null,
            Value(Estimated().Match(line)),
            Value(Cost().Match(line)),
            [],
            children)
        {
            ActualRows = Value(Actual().Match(line), "rows"),
            ActualMilliseconds = Value(Actual().Match(line), "time"),
            Loops = Value(Actual().Match(line), "loops"),
        };
    }

    private static double? Value(Match match, string group = "value") =>
        match.Success && double.TryParse(match.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    [GeneratedRegex(@"\((cost=|actual time=|never executed)", RegexOptions.CultureInvariant)]
    private static partial Regex Numbers();

    [GeneratedRegex(@"\bon (?<table>[^\s()]+)(?: using (?<index>[^\s()]+))?", RegexOptions.CultureInvariant)]
    private static partial Regex Table();

    [GeneratedRegex(@"\(cost=[^)]*?rows=(?<value>[0-9.e+]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Estimated();

    [GeneratedRegex(@"\(cost=(?<value>[0-9.e+]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Cost();

    [GeneratedRegex(@"\(actual time=[0-9.e+]+\.\.(?<time>[0-9.e+]+) rows=(?<rows>[0-9.e+]+) loops=(?<loops>[0-9]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex Actual();
}
