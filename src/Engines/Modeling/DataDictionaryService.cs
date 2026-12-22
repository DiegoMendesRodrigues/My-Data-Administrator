using System.Net;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Engines.Modeling;

/// <summary>The dictionary as text: names come from a database, so both formats escape them.</summary>
internal sealed class DataDictionaryService : IDataDictionaryService
{
    public string ToMarkdown(SchemaSnapshot snapshot, DictionaryLabels labels)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(labels);
        var text = new StringBuilder($"# {Md(labels.Title)}: {Md(snapshot.DatabaseName ?? snapshot.Dialect)}\n");
        foreach (var table in snapshot.Tables)
        {
            text.Append($"\n## {Md(Name(table))}\n\n| {Md(labels.Column)} | {Md(labels.Type)} | {Md(labels.Required)} | {Md(labels.Default)} | {Md(labels.Keys)} |\n|---|---|---|---|---|\n");
            foreach (var column in table.Columns)
            {
                text.Append($"| {Md(column.Name)} | {Md(column.NativeType)} | {Md(column.IsNullable ? labels.No : labels.Yes)} | {Md(column.DefaultValue ?? string.Empty)} | {Md(Keys(table, column, labels))} |\n");
            }

            foreach (var (heading, lines) in Sections(table, labels))
            {
                text.Append($"\n**{Md(heading)}**\n\n");
                foreach (var line in lines)
                {
                    text.Append($"- {Md(line)}\n");
                }
            }
        }

        if (snapshot.Warnings.Count > 0)
        {
            text.Append($"\n## {Md(labels.Warnings)}\n\n");
            foreach (var warning in snapshot.Warnings)
            {
                text.Append($"- {Md(warning.Message)}\n");
            }
        }

        return text.ToString();
    }

    public string ToHtml(SchemaSnapshot snapshot, DictionaryLabels labels)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(labels);
        var title = H($"{labels.Title}: {snapshot.DatabaseName ?? snapshot.Dialect}");
        var text = new StringBuilder(
            $"<!DOCTYPE html>\n<html>\n<head>\n<meta charset=\"utf-8\">\n<title>{title}</title>\n"
            + "<style>body{font-family:sans-serif}table{border-collapse:collapse}td,th{border:1px solid #999;padding:4px 8px;text-align:left}</style>\n"
            + $"</head>\n<body>\n<h1>{title}</h1>\n");
        foreach (var table in snapshot.Tables)
        {
            text.Append($"<h2>{H(Name(table))}</h2>\n<table>\n<tr><th>{H(labels.Column)}</th><th>{H(labels.Type)}</th><th>{H(labels.Required)}</th><th>{H(labels.Default)}</th><th>{H(labels.Keys)}</th></tr>\n");
            foreach (var column in table.Columns)
            {
                text.Append($"<tr><td>{H(column.Name)}</td><td>{H(column.NativeType)}</td><td>{H(column.IsNullable ? labels.No : labels.Yes)}</td><td>{H(column.DefaultValue ?? string.Empty)}</td><td>{H(Keys(table, column, labels))}</td></tr>\n");
            }

            text.Append("</table>\n");
            foreach (var (heading, lines) in Sections(table, labels))
            {
                text.Append($"<h3>{H(heading)}</h3>\n<ul>\n");
                foreach (var line in lines)
                {
                    text.Append($"<li>{H(line)}</li>\n");
                }

                text.Append("</ul>\n");
            }
        }

        if (snapshot.Warnings.Count > 0)
        {
            text.Append($"<h2>{H(labels.Warnings)}</h2>\n<ul>\n");
            foreach (var warning in snapshot.Warnings)
            {
                text.Append($"<li>{H(warning.Message)}</li>\n");
            }

            text.Append("</ul>\n");
        }

        return text.Append("</body>\n</html>\n").ToString();
    }

    private static string Name(SchemaTable table) => table.Schema is null ? table.Name : $"{table.Schema}.{table.Name}";

    private static string Keys(SchemaTable table, SchemaColumn column, DictionaryLabels labels)
    {
        var keys = new List<string>();
        if (table.PrimaryKey?.Columns.Contains(column.Name) == true)
        {
            keys.Add(labels.PrimaryKey);
        }

        if (column.IsIdentity)
        {
            keys.Add(labels.Identity);
        }

        return string.Join(", ", keys);
    }

    private static IEnumerable<(string Heading, IReadOnlyList<string> Lines)> Sections(SchemaTable table, DictionaryLabels labels)
    {
        var sections = new (string, IReadOnlyList<string>)[]
        {
            (labels.ForeignKeys, [.. table.ForeignKeys.Select(f => $"{string.Join(", ", f.Columns)} → {f.ReferencedTable} ({string.Join(", ", f.ReferencedColumns)})")]),
            (labels.Unique, [.. table.UniqueKeys.Select(k => string.Join(", ", k.Columns))]),
            (labels.Indexes, [.. table.Indexes.Select(i => $"{i.Name} ({string.Join(", ", i.Columns)})")]),
            (labels.Checks, [.. table.Checks.Select(c => c.Expression)]),
        };
        return sections.Where(s => s.Item2.Count > 0);
    }

    private static string H(string value) => WebUtility.HtmlEncode(value);

    // Keeps a name inside its cell and stops it from becoming markup.
    private static string Md(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("`", "\\`", StringComparison.Ordinal)
        .Replace("*", "\\*", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace("\r", " ", StringComparison.Ordinal)
        .Replace("\n", " ", StringComparison.Ordinal);
}
