using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using MyDataAdministrator.Application.Abstractions.Schema;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>Draws the ER diagram on a <see cref="DrawingContext"/> (the screen and the PNG export share it; ADR-MDA-005). Colours are fixed so the picture reads the same in any theme and in the exports.</summary>
internal static class ErPainter
{
    private static readonly Typeface Regular = new(new FontFamily("Cascadia Mono,Consolas,DejaVu Sans Mono,Menlo,monospace"));
    private static readonly Typeface Bold = new(new FontFamily("Cascadia Mono,Consolas,DejaVu Sans Mono,Menlo,monospace"), FontStyle.Normal, FontWeight.Bold);
    private static readonly IBrush Paper = Brushes.White;
    private static readonly IBrush HeaderFill = new SolidColorBrush(Color.FromRgb(0xDD, 0xE6, 0xF3));
    private static readonly IBrush SelectedFill = new SolidColorBrush(Color.FromRgb(0xFF, 0xE9, 0xA8));
    private static readonly IBrush Ink = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
    private static readonly Pen BoxPen = new(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)), 1);
    private static readonly Pen SelectedPen = new(new SolidColorBrush(Color.FromRgb(0xC0, 0x6A, 0x00)), 2.5);
    private static readonly Pen LinePen = new(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)), 1.2);
    private static readonly Pen RelatedPen = new(new SolidColorBrush(Color.FromRgb(0xC0, 0x6A, 0x00)), 2);

    /// <summary>The box under a point of the diagram, if any.</summary>
    public static ErBox? HitTest(ErDiagramModel model, Point point) =>
        model.Boxes.LastOrDefault(b => point.X >= b.X && point.X <= b.X + b.Width && point.Y >= b.Y && point.Y <= b.Y + b.Height);

    /// <summary>Paints what intersects <paramref name="visible"/> (in diagram units); text is skipped when <paramref name="withText"/> is false (far zoom).</summary>
    /// <param name="context">Where to draw.</param>
    /// <param name="model">The diagram.</param>
    /// <param name="selectedId">Key of the selected table, if any.</param>
    /// <param name="visible">The part that shows.</param>
    /// <param name="withText">Whether to draw the texts.</param>
    /// <param name="texts">Texts already laid out, kept by who paints the same diagram again and again (panning and zooming).</param>
    public static void Paint(
        DrawingContext context, ErDiagramModel model, string? selectedId, Rect visible, bool withText, Dictionary<(string Text, bool Bold), TextLayout> texts)
    {
        foreach (var edge in model.Edges)
        {
            var related = selectedId is not null && (edge.ChildId == selectedId || edge.ParentId == selectedId);
            var pen = related ? RelatedPen : LinePen;
            foreach (var line in edge.Lines)
            {
                if (new Rect(Math.Min(line.X1, line.X2) - 2, Math.Min(line.Y1, line.Y2) - 2, Math.Abs(line.X2 - line.X1) + 4, Math.Abs(line.Y2 - line.Y1) + 4).Intersects(visible))
                {
                    context.DrawLine(pen, new Point(line.X1, line.Y1), new Point(line.X2, line.Y2));
                }
            }

            if (edge.Circle is { } c)
            {
                context.DrawEllipse(Paper, pen, new Point(c.X, c.Y), c.Radius, c.Radius);
            }
        }

        foreach (var box in model.Boxes)
        {
            var bounds = new Rect(box.X, box.Y, box.Width, box.Height);
            if (!bounds.Intersects(visible))
            {
                continue;
            }

            var selected = box.Id == selectedId;
            context.DrawRectangle(Paper, selected ? SelectedPen : BoxPen, bounds);
            context.DrawRectangle(selected ? SelectedFill : HeaderFill, selected ? SelectedPen : BoxPen, new Rect(box.X, box.Y, box.Width, ErMetrics.HeaderHeight));
            if (!withText)
            {
                continue;
            }

            Text(texts, box.Title, bold: true).Draw(context, new Point(box.X + ErMetrics.Padding, box.Y + 5));
            for (var i = 0; i < box.Rows.Count; i++)
            {
                Text(texts, box.Rows[i].Text, box.Rows[i].IsKey).Draw(context, new Point(box.X + ErMetrics.Padding, box.Y + ErMetrics.HeaderHeight + i * ErMetrics.RowHeight + 1));
            }
        }
    }

    // Laying a text out is most of the cost of a frame: a large diagram has thousands of them on the screen.
    private static TextLayout Text(Dictionary<(string Text, bool Bold), TextLayout> texts, string text, bool bold)
    {
        if (!texts.TryGetValue((text, bold), out var laidOut))
        {
            laidOut = new TextLayout(text, bold ? Bold : Regular, ErMetrics.FontSize, Ink);
            texts[(text, bold)] = laidOut;
        }

        return laidOut;
    }
}
