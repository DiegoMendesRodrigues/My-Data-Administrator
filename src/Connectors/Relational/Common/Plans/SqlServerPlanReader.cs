using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Connectors.Relational.Plans;

/// <summary>Reads the XML of <c>SHOWPLAN_XML</c>: each <c>RelOp</c> is a step.</summary>
internal static class SqlServerPlanReader
{
    public static PlanNode? Read(string text)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        var first = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "RelOp");
        var budget = JsonPlanReader.MaxNodes;
        return first is null ? null : Node(first, ref budget, 0);
    }

    private static PlanNode? Node(XElement element, ref int budget, int depth)
    {
        if (--budget < 0 || depth > 200 || (string?)element.Attribute("PhysicalOp") is not { } physical
            || Number(element, "EstimateRows") is not { } rows)
        {
            return null;
        }

        var logical = (string?)element.Attribute("LogicalOp");
        var own = Own(element).ToList();
        var children = new List<PlanNode>();
        foreach (var child in own.Where(e => e.Name.LocalName == "RelOp"))
        {
            if (Node(child, ref budget, depth + 1) is not { } read)
            {
                return null;
            }

            children.Add(read);
        }

        var target = own.FirstOrDefault(e => e.Name.LocalName == "Object" && e.Attribute("Table") is not null);
        var details = element.Attributes()
            .Where(a => a.Name.LocalName is not ("PhysicalOp" or "EstimateRows" or "EstimatedTotalSubtreeCost"))
            .Select(a => new PlanDetail(a.Name.LocalName, a.Value))
            .ToList();
        details.AddRange(own.Where(e => e.Name.LocalName == "Predicate")
            .SelectMany(p => p.Descendants().Attributes("ScalarString").Take(1))
            .Select(a => new PlanDetail("Predicate", a.Value)));
        // A measured plan has one counter per thread: rows add up, and the step took as long as its slowest thread.
        var threads = own.Where(e => e.Name.LocalName == "RunTimeCountersPerThread").ToList();
        var loops = threads.Count == 0 ? (double?)null : threads.Sum(t => Number(t, "ActualExecutions") ?? 0);
        return new PlanNode(
            logical is null || logical == physical ? physical : $"{physical} ({logical})",
            Name(target, "Table"),
            Name(target, "Index"),
            rows,
            Number(element, "EstimatedTotalSubtreeCost"),
            details,
            children)
        {
            ActualRows = threads.Count == 0 ? null : threads.Sum(t => Number(t, "ActualRows") ?? 0) / Math.Max(1, loops ?? 1),
            ActualMilliseconds = threads.Count == 0 ? null : threads.Max(t => Number(t, "ActualElapsedms")),
            Loops = loops,
        };
    }

    // The elements of this step: everything below it down to (and including) the next RelOp.
    private static IEnumerable<XElement> Own(XElement element)
    {
        var pending = new Stack<XElement>(element.Elements().Reverse());
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            yield return next;
            if (next.Name.LocalName != "RelOp")
            {
                foreach (var child in next.Elements().Reverse())
                {
                    pending.Push(child);
                }
            }
        }
    }

    private static string? Name(XElement? target, string attribute) => ((string?)target?.Attribute(attribute))?.Trim('[', ']');

    private static double? Number(XElement element, string attribute) =>
        double.TryParse((string?)element.Attribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
