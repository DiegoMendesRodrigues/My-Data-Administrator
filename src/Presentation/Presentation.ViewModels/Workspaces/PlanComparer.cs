using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>What happened to a step from the kept plan to the current one.</summary>
public enum PlanChange
{
    /// <summary>Same step, same numbers.</summary>
    Same,

    /// <summary>Same step, other numbers or index.</summary>
    Changed,

    /// <summary>Only in the current plan.</summary>
    Added,

    /// <summary>Only in the kept plan.</summary>
    Removed,
}

/// <summary>One line of the comparison.</summary>
/// <param name="Depth">Level in the tree.</param>
/// <param name="Change">What happened.</param>
/// <param name="Title">The step.</param>
/// <param name="Numbers">Rows and cost, kept → current.</param>
public sealed record PlanDifference(int Depth, PlanChange Change, string Title, string Numbers)
{
    /// <summary>The line as text, indented by level.</summary>
    public string Text => new string(' ', Depth * 3) + Change switch { PlanChange.Added => "+ ", PlanChange.Removed => "− ", PlanChange.Changed => "~ ", _ => "  " }
        + Title + (Numbers.Length > 0 ? "   " + Numbers : string.Empty);
}

/// <summary>
/// Puts two plans side by side. Steps are the same when they do the same operation on the same object; children are matched
/// in order (longest common sequence), and what has no partner was added or removed with everything below it.
/// </summary>
internal static class PlanComparer
{
    public static IReadOnlyList<PlanDifference> Compare(PlanNode kept, PlanNode current)
    {
        var lines = new List<PlanDifference>();
        if (Same(kept, current))
        {
            Pair(kept, current, 0, lines);
        }
        else
        {
            Whole(kept, 0, PlanChange.Removed, lines);
            Whole(current, 0, PlanChange.Added, lines);
        }

        return lines;
    }

    private static bool Same(PlanNode a, PlanNode b) => a.Operation == b.Operation && a.ObjectName == b.ObjectName;

    internal static string Title(PlanNode node) => node.Operation
        + (node.ObjectName is { } name && !node.Operation.Split(' ').Contains(name, StringComparer.OrdinalIgnoreCase) ? " · " + name : string.Empty)
        + (node.IndexName is { } index ? " (" + index + ")" : string.Empty);

    private static string Value(double? value) => value is { } v ? v.ToString("#,0.####", CultureInfo.CurrentCulture) : "?";

    private static string Numbers(PlanNode? kept, PlanNode? current)
    {
        var parts = new List<string>();
        foreach (var (label, a, b) in new[] { ("≈", kept?.EstimatedRows, current?.EstimatedRows), ("$", kept?.Cost, current?.Cost) })
        {
            if (a is null && b is null)
            {
                continue;
            }

            parts.Add(label + " " + (kept is null || current is null || a == b ? Value(a ?? b) : Value(a) + " → " + Value(b)));
        }

        return string.Join("   ", parts);
    }

    private static void Pair(PlanNode kept, PlanNode current, int depth, List<PlanDifference> lines)
    {
        var changed = kept.IndexName != current.IndexName || kept.EstimatedRows != current.EstimatedRows || kept.Cost != current.Cost;
        lines.Add(new PlanDifference(depth, changed ? PlanChange.Changed : PlanChange.Same, Title(current), Numbers(kept, current)));

        var a = kept.Children;
        var b = current.Children;
        var length = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
        {
            for (var j = b.Count - 1; j >= 0; j--)
            {
                length[i, j] = Same(a[i], b[j]) ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
            }
        }

        for (int i = 0, j = 0; i < a.Count || j < b.Count;)
        {
            if (i < a.Count && j < b.Count && Same(a[i], b[j]))
            {
                Pair(a[i++], b[j++], depth + 1, lines);
            }
            else if (j >= b.Count || (i < a.Count && length[i + 1, j] >= length[i, j + 1]))
            {
                Whole(a[i++], depth + 1, PlanChange.Removed, lines);
            }
            else
            {
                Whole(b[j++], depth + 1, PlanChange.Added, lines);
            }
        }
    }

    private static void Whole(PlanNode node, int depth, PlanChange change, List<PlanDifference> lines)
    {
        lines.Add(new PlanDifference(depth, change, Title(node), Numbers(node, null)));
        foreach (var child in node.Children)
        {
            Whole(child, depth + 1, change, lines);
        }
    }
}

/// <summary>The plan kept for comparison on one connection, in memory only.</summary>
public sealed class PlanShelf
{
    // The shelf lives as long as the application: it must not keep every plan that was ever shown.
    private readonly List<WeakReference<PlanViewModel>> _shown = [];

    internal PlanNode? Kept { get; private set; }

    /// <summary>Tells <paramref name="plan"/>, while someone shows it, that another one was kept.</summary>
    internal void Watch(PlanViewModel plan)
    {
        _shown.RemoveAll(p => !p.TryGetTarget(out _));
        _shown.Add(new WeakReference<PlanViewModel>(plan));
    }

    internal void Keep(PlanNode plan)
    {
        Kept = plan;
        foreach (var shown in _shown.ToArray())
        {
            if (shown.TryGetTarget(out var view))
            {
                view.OnKept();
            }
        }
    }
}
