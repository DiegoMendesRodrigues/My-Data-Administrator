using System.Text;
using System.Text.RegularExpressions;

namespace MyDataAdministrator.Presentation.ViewModels.Manual;

/// <summary>
/// Reads the small Markdown subset the manual is written in (ADR-MDA-106): headings with an identifier, paragraphs, flat
/// lists, fenced code, notes, screenshots, bold, italic, code, links to sections and <c>{key:id}</c>. Anything else is an
/// error, so no HTML and no external address ever gets into the window.
/// </summary>
public static partial class ManualParser
{
    /// <summary>Reads the files of one language, in the order of their names.</summary>
    /// <param name="files">Name and text of each file.</param>
    /// <param name="key">The keys of a function, for <c>{key:id}</c>.</param>
    /// <exception cref="FormatException">The text is outside the subset.</exception>
    public static ManualDocument Parse(IReadOnlyList<(string Name, string Text)> files, Func<string, string> key)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(key);
        var chapters = new List<ManualChapter>();
        var segment = 0;
        var number = 0;
        foreach (var (name, text) in files.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            var sections = ParseFile(name, text, key, ref segment);
            // The file named 00 is the introduction and has no number.
            chapters.Add(new ManualChapter(name.StartsWith("00", StringComparison.Ordinal) ? 0 : ++number, sections));
        }

        return new ManualDocument(chapters);
    }

    private static List<ManualSection> ParseFile(string name, string text, Func<string, string> key, ref int segment)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var sections = new List<ManualSection>();
        var blocks = new List<ManualBlock>();
        var covers = new List<string>();
        (string Id, int Level, string Title)? heading = null;
        var next = segment;

        ManualSegment Segment(string source) => new(next++, Inlines(source, key, name));

        void Close()
        {
            if (heading is { } open)
            {
                sections.Add(new ManualSection(open.Id, open.Level, open.Title, [.. blocks], [.. covers]));
            }

            blocks.Clear();
            covers.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.Length == 0)
            {
                continue;
            }

            if (Heading().Match(line) is { Success: true } title)
            {
                Close();
                var level = title.Groups[1].Length;
                if ((level == 1) != (sections.Count == 0 && heading is null))
                {
                    throw new FormatException($"{name}:{i + 1}: one chapter heading, at the start of the file.");
                }

                var caption = Segment(title.Groups[2].Value);
                heading = (title.Groups[3].Value, level, caption.Text);
                blocks.Add(new ManualBlock(ManualBlockKind.Heading, [caption]));
                continue;
            }

            if (heading is null)
            {
                throw new FormatException($"{name}:{i + 1}: text before the chapter heading.");
            }

            if (Covers().Match(line) is { Success: true } covered)
            {
                covers.AddRange(covered.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
            else if (line.StartsWith("```", StringComparison.Ordinal))
            {
                var code = new StringBuilder();
                for (i++; i < lines.Length && !lines[i].StartsWith("```", StringComparison.Ordinal); i++)
                {
                    code.Append(lines[i]).Append('\n');
                }

                if (i == lines.Length)
                {
                    throw new FormatException($"{name}: a code block is not closed.");
                }

                blocks.Add(new ManualBlock(ManualBlockKind.Code, [new ManualSegment(next++, [new ManualRun(code.ToString().TrimEnd('\n'), Code: true)])]));
            }
            else if (Image().Match(line) is { Success: true } image)
            {
                blocks.Add(new ManualBlock(ManualBlockKind.Image, [Segment(image.Groups[1].Value)], image.Groups[2].Value));
            }
            else if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                blocks.Add(new ManualBlock(ManualBlockKind.Note, [Segment(line[2..])]));
            }
            else if (Item().Match(line) is { Success: true } item)
            {
                var numbered = item.Groups[1].Value != "-";
                var items = new List<ManualSegment> { Segment(item.Groups[2].Value) };
                while (i + 1 < lines.Length && Item().Match(lines[i + 1].TrimEnd()) is { Success: true } more
                    && (more.Groups[1].Value != "-") == numbered)
                {
                    items.Add(Segment(more.Groups[2].Value));
                    i++;
                }

                blocks.Add(new ManualBlock(numbered ? ManualBlockKind.Numbers : ManualBlockKind.Bullets, items));
            }
            else if (line[0] is '#' or '|' or '<' or ' ' or '\t')
            {
                throw new FormatException($"{name}:{i + 1}: syntax the manual does not support.");
            }
            else
            {
                blocks.Add(new ManualBlock(ManualBlockKind.Paragraph, [Segment(line)]));
            }
        }

        Close();
        segment = next;
        return sections;
    }

    private static List<ManualRun> Inlines(string source, Func<string, string> key, string file)
    {
        var text = Key().Replace(source, m => key(m.Groups[1].Value));
        var runs = new List<ManualRun>();
        var at = 0;
        foreach (Match match in Inline().Matches(text))
        {
            if (match.Index > at)
            {
                runs.Add(new ManualRun(text[at..match.Index]));
            }

            if (match.Groups["code"].Success)
            {
                runs.Add(new ManualRun(match.Groups["code"].Value, Code: true));
            }
            else if (match.Groups["bold"].Success)
            {
                runs.Add(new ManualRun(match.Groups["bold"].Value, Bold: true));
            }
            else if (match.Groups["italic"].Success)
            {
                runs.Add(new ManualRun(match.Groups["italic"].Value, Italic: true));
            }
            else if (match.Groups["target"].Value is { Length: > 1 } target && target[0] == '#')
            {
                runs.Add(new ManualRun(match.Groups["label"].Value, Link: target[1..]));
            }
            else
            {
                throw new FormatException($"{file}: only links to sections of the manual are allowed.");
            }

            at = match.Index + match.Length;
        }

        if (at < text.Length)
        {
            runs.Add(new ManualRun(text[at..]));
        }

        return runs;
    }

    [GeneratedRegex(@"^(#{1,3}) (.+?) \{#([a-z0-9-]+)\}$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^<!--\s*covers:\s*(.*?)\s*-->$")]
    private static partial Regex Covers();

    [GeneratedRegex(@"^!\[(.+)\]\(shot:([a-z0-9-]+)\)$")]
    private static partial Regex Image();

    [GeneratedRegex(@"^(-|\d+\.) (.+)$")]
    private static partial Regex Item();

    [GeneratedRegex(@"\{key:([A-Za-z0-9]+)\}")]
    private static partial Regex Key();

    [GeneratedRegex(@"`(?<code>[^`]+)`|\*\*(?<bold>.+?)\*\*|(?<![\w*])\*(?<italic>[^*\s][^*]*?)\*(?![\w*])|\[(?<label>[^\]]+)\]\((?<target>[^)]+)\)")]
    private static partial Regex Inline();
}
