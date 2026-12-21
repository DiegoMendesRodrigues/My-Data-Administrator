using System.Globalization;
using System.Security;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Schema;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>SVG and PDF writers of the ER diagram (ADR-MDA-005): no package, both draw the same boxes, lines and text the screen draws.</summary>
internal static class ErExport
{
    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The diagram as SVG 1.1 text; every name is escaped.</summary>
    public static string ToSvg(ErDiagramModel diagram)
    {
        var svg = new StringBuilder();
        svg.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(diagram.Width)}\" height=\"{N(diagram.Height)}\" viewBox=\"0 0 {N(diagram.Width)} {N(diagram.Height)}\" font-family=\"Consolas, 'DejaVu Sans Mono', monospace\" font-size=\"{N(ErMetrics.FontSize)}\">\n");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{N(diagram.Width)}\" height=\"{N(diagram.Height)}\" fill=\"#ffffff\"/>\n");
        foreach (var edge in diagram.Edges)
        {
            svg.Append("<g stroke=\"#555555\" stroke-width=\"1.2\" fill=\"none\">");
            foreach (var l in edge.Lines)
            {
                svg.Append(CultureInfo.InvariantCulture, $"<line x1=\"{N(l.X1)}\" y1=\"{N(l.Y1)}\" x2=\"{N(l.X2)}\" y2=\"{N(l.Y2)}\"/>");
            }

            if (edge.Circle is { } c)
            {
                svg.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{N(c.X)}\" cy=\"{N(c.Y)}\" r=\"{N(c.Radius)}\" fill=\"#ffffff\"/>");
            }

            svg.Append("</g>\n");
        }

        foreach (var box in diagram.Boxes)
        {
            svg.Append(CultureInfo.InvariantCulture, $"<g><rect x=\"{N(box.X)}\" y=\"{N(box.Y)}\" width=\"{N(box.Width)}\" height=\"{N(box.Height)}\" fill=\"#ffffff\" stroke=\"#333333\"/>");
            svg.Append(CultureInfo.InvariantCulture, $"<rect x=\"{N(box.X)}\" y=\"{N(box.Y)}\" width=\"{N(box.Width)}\" height=\"{N(ErMetrics.HeaderHeight)}\" fill=\"#dde6f3\" stroke=\"#333333\"/>");
            svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(box.X + ErMetrics.Padding)}\" y=\"{N(box.Y + 17)}\" font-weight=\"bold\" xml:space=\"preserve\">{SecurityElement.Escape(box.Title)}</text>");
            for (var i = 0; i < box.Rows.Count; i++)
            {
                var y = box.Y + ErMetrics.HeaderHeight + i * ErMetrics.RowHeight + 13;
                svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{N(box.X + ErMetrics.Padding)}\" y=\"{N(y)}\"{(box.Rows[i].IsKey ? " font-weight=\"bold\"" : string.Empty)} xml:space=\"preserve\">{SecurityElement.Escape(box.Rows[i].Text)}</text>");
            }

            svg.Append("</g>\n");
        }

        svg.Append("</svg>\n");
        return svg.ToString();
    }

    /// <summary>The diagram as a one-page PDF 1.4 with base-14 fonts (Courier, WinAnsi), so any viewer opens it and the text stays selectable.</summary>
    public static byte[] ToPdf(ErDiagramModel diagram)
    {
        // A PDF page is limited to 14400 units a side; a larger drawing is scaled to fit.
        var scale = Math.Min(1.0, 14400.0 / Math.Max(1.0, Math.Max(diagram.Width, diagram.Height)));
        var width = Math.Max(1, diagram.Width * scale);
        var height = Math.Max(1, diagram.Height * scale);
        double Y(double y) => height - y * scale;
        double X(double x) => x * scale;

        var content = new StringBuilder();
        content.Append("0.33 0.33 0.33 RG 1 w\n");
        foreach (var edge in diagram.Edges)
        {
            foreach (var l in edge.Lines)
            {
                content.Append(CultureInfo.InvariantCulture, $"{N(X(l.X1))} {N(Y(l.Y1))} m {N(X(l.X2))} {N(Y(l.Y2))} l S\n");
            }

            if (edge.Circle is { } c)
            {
                AppendCircle(content, X(c.X), Y(c.Y), c.Radius * scale);
            }
        }

        content.Append("0.2 0.2 0.2 RG\n");
        foreach (var box in diagram.Boxes)
        {
            content.Append(CultureInfo.InvariantCulture, $"1 1 1 rg {N(X(box.X))} {N(Y(box.Y + box.Height))} {N(box.Width * scale)} {N(box.Height * scale)} re B\n");
            content.Append(CultureInfo.InvariantCulture, $"0.87 0.9 0.95 rg {N(X(box.X))} {N(Y(box.Y + ErMetrics.HeaderHeight))} {N(box.Width * scale)} {N(ErMetrics.HeaderHeight * scale)} re B\n");
            content.Append("0 g\n");
            AppendText(content, "/F2", X(box.X + ErMetrics.Padding), Y(box.Y + 17), scale, box.Title);
            for (var i = 0; i < box.Rows.Count; i++)
            {
                AppendText(content, box.Rows[i].IsKey ? "/F2" : "/F1", X(box.X + ErMetrics.Padding), Y(box.Y + ErMetrics.HeaderHeight + i * ErMetrics.RowHeight + 13), scale, box.Rows[i].Text);
            }
        }

        var stream = Encoding.Latin1.GetBytes(content.ToString());
        var objects = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(width)} {N(height)}] /Contents 4 0 R /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> >>")),
            Encoding.ASCII.GetBytes($"<< /Length {stream.Length} >>\nstream\n").Concat(stream).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray(),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Courier-Bold /Encoding /WinAnsiEncoding >>"),
        };

        using var output = new MemoryStream();
        void Write(byte[] bytes) => output.Write(bytes, 0, bytes.Length);
        Write(Encoding.ASCII.GetBytes("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            Write(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            Write(objects[i]);
            Write(Encoding.ASCII.GetBytes("\nendobj\n"));
        }

        var xref = output.Position;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(Encoding.ASCII.GetBytes(table.ToString()));
        return output.ToArray();
    }

    private static void AppendText(StringBuilder content, string font, double x, double y, double scale, string text)
    {
        content.Append(CultureInfo.InvariantCulture, $"BT {font} {N(ErMetrics.FontSize * scale)} Tf {N(x)} {N(y)} Td (");
        foreach (var ch in text)
        {
            if (ch is '\\' or '(' or ')')
            {
                content.Append('\\').Append(ch);
            }
            else if (ch is < ' ' or > 'ÿ')
            {
                content.Append(ch == '…' ? '\u0085' : '?'); // WinAnsi has the ellipsis at 0x85
            }
            else
            {
                content.Append(ch);
            }
        }

        content.Append(") Tj ET\n");
    }

    private static void AppendCircle(StringBuilder content, double cx, double cy, double r)
    {
        const double k = 0.5522847498;
        var o = r * k;
        content.Append(CultureInfo.InvariantCulture,
            $"1 1 1 rg {N(cx + r)} {N(cy)} m {N(cx + r)} {N(cy + o)} {N(cx + o)} {N(cy + r)} {N(cx)} {N(cy + r)} c {N(cx - o)} {N(cy + r)} {N(cx - r)} {N(cy + o)} {N(cx - r)} {N(cy)} c {N(cx - r)} {N(cy - o)} {N(cx - o)} {N(cy - r)} {N(cx)} {N(cy - r)} c {N(cx + o)} {N(cy - r)} {N(cx + r)} {N(cy - o)} {N(cx + r)} {N(cy)} c B\n");
    }
}
