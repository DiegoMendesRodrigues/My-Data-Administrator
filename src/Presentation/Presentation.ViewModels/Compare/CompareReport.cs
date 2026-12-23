using System.IO.Compression;
using System.Security;
using System.Text;

namespace MyDataAdministrator.Presentation.ViewModels.Compare;

/// <summary>How much attention one result of the comparison asks for.</summary>
public enum CompareSeverity
{
    /// <summary>The current database can receive it without risk.</summary>
    Notice,

    /// <summary>It can be applied, but something may be lost or was not compared.</summary>
    Medium,

    /// <summary>The dialect of the current database cannot reproduce it.</summary>
    Severe,
}

/// <summary>One block of the exported report: its title and its lines, each with a severity or none.</summary>
internal sealed record ReportSection(string Title, IReadOnlyList<(string? Label, CompareSeverity? Severity, string Text)> Lines);

/// <summary>Writes the result of a comparison as plain text, Markdown or a Word document.</summary>
internal static class CompareReport
{
    public static string ToText(string title, IReadOnlyList<string> header, IReadOnlyList<ReportSection> sections, string scriptTitle, string script)
    {
        var text = new StringBuilder().AppendLine(title);
        foreach (var line in header)
        {
            text.AppendLine(line);
        }

        foreach (var section in sections)
        {
            text.AppendLine().AppendLine(section.Title);
            foreach (var (label, _, line) in section.Lines)
            {
                text.Append("  ").AppendLine(label is null ? line : $"[{label}] {line}");
            }
        }

        if (script.Length > 0)
        {
            text.AppendLine().AppendLine(scriptTitle).AppendLine(script);
        }

        return text.ToString();
    }

    public static string ToMarkdown(string title, IReadOnlyList<string> header, IReadOnlyList<ReportSection> sections, string scriptTitle, string script)
    {
        var text = new StringBuilder().Append("# ").AppendLine(title).AppendLine();
        foreach (var line in header)
        {
            text.Append("- ").AppendLine(Escape(line));
        }

        foreach (var section in sections)
        {
            text.AppendLine().Append("## ").AppendLine(Escape(section.Title)).AppendLine();
            foreach (var (label, severity, line) in section.Lines)
            {
                var mark = severity switch
                {
                    CompareSeverity.Severe => "🔴 ",
                    CompareSeverity.Medium => "🟠 ",
                    CompareSeverity.Notice => "🟢 ",
                    _ => string.Empty,
                };
                text.Append("- ").Append(mark).Append(label is null ? string.Empty : $"**{label}** ").AppendLine(Escape(line));
            }
        }

        if (script.Length > 0)
        {
            // The fence is longer than any run of back quotes of the script (MySQL quotes names with them).
            var fence = "```";
            while (script.Contains(fence, StringComparison.Ordinal))
            {
                fence += "`";
            }

            text.AppendLine().Append("## ").AppendLine(scriptTitle).AppendLine().Append(fence).AppendLine("sql").AppendLine(script).AppendLine(fence);
        }

        return text.ToString();
    }

    public static byte[] ToWord(string title, IReadOnlyList<string> header, IReadOnlyList<ReportSection> sections, string scriptTitle, string script)
    {
        var body = new StringBuilder();
        Paragraph(body, title, size: 32, bold: true);
        foreach (var line in header)
        {
            Paragraph(body, line);
        }

        foreach (var section in sections)
        {
            Paragraph(body, section.Title, size: 26, bold: true);
            foreach (var (label, severity, line) in section.Lines)
            {
                var color = severity switch
                {
                    CompareSeverity.Severe => "C42B1C",
                    CompareSeverity.Medium => "D97706",
                    CompareSeverity.Notice => "107C10",
                    _ => null,
                };
                body.Append("<w:p>");
                if (label is not null)
                {
                    Run(body, $"● {label}  ", color: color, bold: true);
                }

                Run(body, line);
                body.Append("</w:p>");
            }
        }

        if (script.Length > 0)
        {
            Paragraph(body, scriptTitle, size: 26, bold: true);
            foreach (var line in script.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                body.Append("<w:p><w:pPr><w:spacing w:after=\"0\"/></w:pPr>");
                Run(body, line, size: 18, font: "Consolas");
                body.Append("</w:p>");
            }
        }

        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
                + "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Add(zip, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Add(zip, "word/document.xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                + body + "<w:sectPr/></w:body></w:document>");
        }

        return bytes.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        writer.Write(xml);
    }

    private static void Paragraph(StringBuilder body, string text, int size = 22, bool bold = false)
    {
        body.Append("<w:p>");
        Run(body, text, size: size, bold: bold);
        body.Append("</w:p>");
    }

    private static void Run(StringBuilder body, string text, int size = 22, bool bold = false, string? color = null, string? font = null)
    {
        body.Append("<w:r><w:rPr>");
        if (font is not null)
        {
            body.Append("<w:rFonts w:ascii=\"").Append(font).Append("\" w:hAnsi=\"").Append(font).Append("\"/>");
        }

        if (bold)
        {
            body.Append("<w:b/>");
        }

        if (color is not null)
        {
            body.Append("<w:color w:val=\"").Append(color).Append("\"/>");
        }

        // Characters that XML does not allow would make Word refuse the whole file; half of a surrogate pair is one of them.
        var clean = string.Concat(text.EnumerateRunes().Where(r => r.Value is '\t' or not ('\uFFFE' or '\uFFFF') && !Rune.IsControl(r)));
        body.Append("<w:sz w:val=\"").Append(size).Append("\"/></w:rPr><w:t xml:space=\"preserve\">")
            .Append(SecurityElement.Escape(clean)).Append("</w:t></w:r>");
    }

    // Names from the database must not turn into Markdown or HTML.
    private static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '|')
            {
                escaped.Append('\\');
            }

            escaped.Append(c is '\r' or '\n' ? ' ' : c);
        }

        return escaped.ToString();
    }
}
