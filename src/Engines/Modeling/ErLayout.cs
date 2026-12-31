using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>
/// Layered layout of the ER diagram (ADR-MDA-005): a table goes one layer to the right of the tables it references (cycles are
/// broken at the first back edge of a depth-first walk), tables of a layer are ordered by the average position of their neighbours
/// (a few sweeps of the barycentre heuristic), and every relationship is an orthogonal path with Crow's Foot marks. It is
/// deterministic and has no dependency on the UI.
/// </summary>
internal static class ErLayout
{
    private const int Sweeps = 4;
    private const double Mark = 9;

    public static string KeyOf(SchemaTable table) => table.Schema is null ? table.Name : table.Schema + "." + table.Name;

    public static ErDiagramModel Compute(SchemaSnapshot snapshot)
    {
        var tables = snapshot.Tables;
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < tables.Count; i++)
        {
            index[KeyOf(tables[i])] = i;
        }

        var relations = new List<(int Child, int Parent, SchemaForeignKey Fk)>();
        for (var i = 0; i < tables.Count; i++)
        {
            foreach (var fk in tables[i].ForeignKeys)
            {
                var parentKey = fk.ReferencedSchema is null ? fk.ReferencedTable : fk.ReferencedSchema + "." + fk.ReferencedTable;
                if (index.TryGetValue(parentKey, out var parent) || (fk.ReferencedSchema is null && TryFindUnqualified(tables, fk.ReferencedTable, out parent)))
                {
                    relations.Add((i, parent, fk));
                }
            }
        }

        var layer = Layers(tables.Count, relations);
        var boxes = tables.Select(Box).ToArray();
        var layers = Enumerable.Range(0, (layer.Length == 0 ? 0 : layer.Max()) + 1).Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < tables.Count; i++)
        {
            layers[layer[i]].Add(i);
        }

        Order(layers, relations);

        var x = ErMetrics.Margin;
        var positions = new (double X, double Y)[tables.Count];
        var height = 0.0;
        foreach (var column in layers)
        {
            var y = ErMetrics.Margin;
            var width = column.Count == 0 ? 0 : column.Max(i => boxes[i].Width);
            foreach (var i in column)
            {
                positions[i] = (x, y);
                y += boxes[i].Height + ErMetrics.BoxGap;
            }

            height = Math.Max(height, y - ErMetrics.BoxGap + ErMetrics.Margin);
            x += width + ErMetrics.LayerGap;
        }

        var placed = boxes.Select((b, i) => b with { X = positions[i].X, Y = positions[i].Y }).ToArray();
        var edges = new List<ErEdge>();
        var extraRight = 0.0;
        foreach (var group in relations.GroupBy(r => r.Parent))
        {
            var slot = 0;
            foreach (var (child, parent, fk) in group)
            {
                edges.Add(Route(placed[child], placed[parent], tables[child], fk, slot++, layer[child], layer[parent]));
            }
        }

        foreach (var edge in edges)
        {
            extraRight = Math.Max(extraRight, edge.Lines.Max(l => Math.Max(l.X1, l.X2)));
        }

        var totalWidth = Math.Max(x - ErMetrics.LayerGap + ErMetrics.Margin, extraRight + ErMetrics.Margin);
        return new ErDiagramModel(placed, edges, tables.Count == 0 ? ErMetrics.Margin * 2 : totalWidth, tables.Count == 0 ? ErMetrics.Margin * 2 : height);
    }

    private static bool TryFindUnqualified(IReadOnlyList<SchemaTable> tables, string name, out int found)
    {
        for (var i = 0; i < tables.Count; i++)
        {
            if (string.Equals(tables[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                found = i;
                return true;
            }
        }

        found = -1;
        return false;
    }

    private static ErBox Box(SchemaTable table)
    {
        var pk = new HashSet<string>(table.PrimaryKey?.Columns ?? [], StringComparer.OrdinalIgnoreCase);
        var fk = new HashSet<string>(table.ForeignKeys.SelectMany(f => f.Columns), StringComparer.OrdinalIgnoreCase);
        var rows = new List<ErRow>();
        foreach (var column in table.Columns.Take(table.Columns.Count > ErMetrics.MaxRows ? ErMetrics.MaxRows - 1 : ErMetrics.MaxRows))
        {
            var marks = (pk.Contains(column.Name) ? "PK" : "  ") + (fk.Contains(column.Name) ? "FK " : "   ");
            rows.Add(new ErRow($"{marks}{column.Name}  {column.NativeType}", pk.Contains(column.Name)));
        }

        if (table.Columns.Count > ErMetrics.MaxRows)
        {
            rows.Add(new ErRow($"… +{table.Columns.Count - rows.Count}", false));
        }

        var title = KeyOf(table);
        var chars = Math.Max(title.Length, rows.Count == 0 ? 0 : rows.Max(r => r.Text.Length));
        return new ErBox(title, title, rows, 0, 0, chars * ErMetrics.CharWidth + ErMetrics.Padding * 2, ErMetrics.HeaderHeight + Math.Max(1, rows.Count) * ErMetrics.RowHeight);
    }

    private static int[] Layers(int count, List<(int Child, int Parent, SchemaForeignKey Fk)> relations)
    {
        // Parents of each table, without self references; back edges of the depth-first walk are dropped.
        var parents = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        foreach (var (child, parent, _) in relations)
        {
            if (child != parent && !parents[child].Contains(parent))
            {
                parents[child].Add(parent);
            }
        }

        var state = new int[count];
        var layer = new int[count];
        var kept = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        for (var root = 0; root < count; root++)
        {
            if (state[root] != 0)
            {
                continue;
            }

            var stack = new Stack<(int Node, int Next)>();
            stack.Push((root, 0));
            state[root] = 1;
            while (stack.Count > 0)
            {
                var (node, next) = stack.Pop();
                if (next < parents[node].Count)
                {
                    stack.Push((node, next + 1));
                    var parent = parents[node][next];
                    if (state[parent] == 1)
                    {
                        continue; // back edge: a cycle, left out of the layering
                    }

                    kept[node].Add(parent);
                    if (state[parent] == 0)
                    {
                        state[parent] = 1;
                        stack.Push((parent, 0));
                    }
                }
                else
                {
                    state[node] = 2;
                    layer[node] = kept[node].Count == 0 ? 0 : kept[node].Max(p => layer[p]) + 1;
                }
            }
        }

        return layer;
    }

    private static void Order(List<int>[] layers, List<(int Child, int Parent, SchemaForeignKey Fk)> relations)
    {
        var neighbours = new Dictionary<int, List<int>>();
        foreach (var (child, parent, _) in relations)
        {
            if (child == parent)
            {
                continue;
            }

            (neighbours.TryGetValue(child, out var a) ? a : neighbours[child] = []).Add(parent);
            (neighbours.TryGetValue(parent, out var b) ? b : neighbours[parent] = []).Add(child);
        }

        var position = new Dictionary<int, double>();
        var layerOf = new Dictionary<int, int>();
        void Record(List<int> layer)
        {
            for (var i = 0; i < layer.Count; i++)
            {
                position[layer[i]] = i;
            }
        }

        for (var l = 0; l < layers.Length; l++)
        {
            Record(layers[l]);
            foreach (var table in layers[l])
            {
                layerOf[table] = l;
            }
        }

        for (var sweep = 0; sweep < Sweeps; sweep++)
        {
            var forward = sweep % 2 == 0;
            for (var step = 1; step < layers.Length; step++)
            {
                var current = layers[forward ? step : layers.Length - 1 - step];
                var fixedLayer = forward ? step - 1 : layers.Length - step;
                var weights = current.ToDictionary(
                    t => t,
                    t => neighbours.TryGetValue(t, out var list) && list.Where(n => layerOf[n] == fixedLayer).ToList() is { Count: > 0 } near
                        ? near.Average(n => position[n])
                        : position[t]);
                var sorted = current.OrderBy(t => weights[t]).ThenBy(t => t).ToList();
                current.Clear();
                current.AddRange(sorted);
                Record(current);
            }
        }
    }

    private static ErEdge Route(ErBox child, ErBox parent, SchemaTable childTable, SchemaForeignKey fk, int slot, int childLayer, int parentLayer)
    {
        var rowIndex = Math.Max(0, childTable.Columns.ToList().FindIndex(c => string.Equals(c.Name, fk.Columns[0], StringComparison.OrdinalIgnoreCase)));
        rowIndex = Math.Min(rowIndex, Math.Max(0, child.Rows.Count - 1));
        var cy = child.Y + ErMetrics.HeaderHeight + rowIndex * ErMetrics.RowHeight + ErMetrics.RowHeight / 2;
        var py = parent.Y + ErMetrics.HeaderHeight / 2;
        var lines = new List<ErLine>();
        double sx;
        double ex;
        double direction;
        if (childLayer > parentLayer)
        {
            sx = child.X;
            ex = parent.X + parent.Width;
            var mid = ex + (sx - ex) * (0.35 + 0.1 * (slot % 5));
            lines.Add(new ErLine(sx, cy, mid, cy));
            lines.Add(new ErLine(mid, cy, mid, py));
            lines.Add(new ErLine(mid, py, ex, py));
            direction = -1; // the child end looks to the left
        }
        else
        {
            // Same layer (self reference or a cycle): go out on the right side and come back.
            sx = child.X + child.Width;
            ex = parent.X + parent.Width;
            var around = Math.Max(sx, ex) + 22 + slot * 8;
            lines.Add(new ErLine(sx, cy, around, cy));
            lines.Add(new ErLine(around, cy, around, py));
            lines.Add(new ErLine(around, py, ex, py));
            direction = 1;
        }

        // Crow's foot at the child end: three prongs from a point away from the box to the box edge.
        var foot = sx + direction * Mark;
        lines.Add(new ErLine(foot, cy, sx, cy - Mark / 2));
        lines.Add(new ErLine(foot, cy, sx, cy + Mark / 2));
        lines.Add(new ErLine(foot, cy, sx, cy));

        // One at the parent end: a bar across the line.
        var barX = ex + Mark;
        lines.Add(new ErLine(barX, py - Mark / 2, barX, py + Mark / 2));

        var optional = fk.Columns.Any(c => childTable.Columns.Any(col => string.Equals(col.Name, c, StringComparison.OrdinalIgnoreCase) && col.IsNullable));
        var circle = optional ? new ErCircle(foot + direction * 5, cy, 4) : null;
        return new ErEdge(child.Id, parent.Id, lines, circle);
    }
}
