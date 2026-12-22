using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Ai;

/// <summary>
/// Writes structure, statements and plans as data blocks. Only names, types, keys and masked expressions go in; there is
/// no way to put a row of data here.
/// </summary>
internal sealed class AiContextText(ISqlLiteralMasker masker, string connectorId, bool maskNames, IDictionary<string, string> originals)
{
    public string Name(string name)
    {
        if (!maskNames)
        {
            return name;
        }

        foreach (var pair in originals)
        {
            if (string.Equals(pair.Value.Trim('"', '`', '[', ']'), name, StringComparison.OrdinalIgnoreCase) && pair.Key.StartsWith("[[n", StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        var marker = $"[[n{originals.Keys.Count(k => k.StartsWith("[[n", StringComparison.Ordinal)) + 1}]]";
        originals[marker] = name;
        return marker;
    }

    public Result<string> Statement(string sql)
    {
        var masked = masker.Mask(connectorId, sql, maskNames, originals);
        return masked.IsFailure ? masked.Error! : masked.Value.Text;
    }

    // An expression the lexer cannot read is left out rather than sent as it is.
    private string? Expression(string? expression) =>
        expression is null ? null : masker.Mask(connectorId, expression, maskNames, originals) is { IsSuccess: true } m ? m.Value.Text : "(hidden)";

    // An enum type carries its values: enum('a','b').
    private string? Type(string type) => type.Contains('\'', StringComparison.Ordinal) ? Expression(type) : type;

    public string Table(SchemaTable table) => JsonSerializer.Serialize(new
    {
        table = table.Schema is null ? Name(table.Name) : $"{Name(table.Schema)}.{Name(table.Name)}",
        columns = table.Columns.Select(c => new
        {
            name = Name(c.Name),
            type = Type(c.NativeType),
            nullable = c.IsNullable,
            identity = c.IsIdentity,
            defaultValue = Expression(c.DefaultValue),
        }),
        primaryKey = table.PrimaryKey?.Columns.Select(Name),
        unique = table.UniqueKeys.Select(k => k.Columns.Select(Name)),
        foreignKeys = table.ForeignKeys.Select(f => new { columns = f.Columns.Select(Name), references = Name(f.ReferencedTable), referencedColumns = f.ReferencedColumns.Select(Name) }),
        indexes = table.Indexes.Select(i => new { columns = i.Columns.Select(Name), unique = i.IsUnique }),
        checks = table.Checks.Select(c => Expression(c.Expression)),
    });

    /// <summary>
    /// A plan with quoted text and numbers hidden, keeping the cost, rows and width estimates. It is read as one text, because a
    /// literal may have line breaks; with an escaped quote the end of a literal is not certain, so everything up to the last quote goes.
    /// </summary>
    public string Plan(IEnumerable<string> lines)
    {
        var line = string.Join('\n', lines);
        var escaped = line.Contains("\\'", StringComparison.Ordinal) || line.Contains("\\\"", StringComparison.Ordinal);
        var text = new StringBuilder(line.Length);
        var i = 0;
        var keepNumbers = false;
        while (i < line.Length)
        {
            var c = line[i];
            if (c is '\'' or '"')
            {
                var end = escaped ? line.LastIndexOf(c) : line.IndexOf(c, i + 1);
                end = end <= i ? line.Length - 1 : end;
                text.Append(c == '"' && !maskNames ? line[i..(end + 1)] : "?");
                i = end + 1;
            }
            else if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_'))
                {
                    i++;
                }

                var word = line[start..i];
                keepNumbers = word is "cost" or "rows" or "width" && i < line.Length && line[i] == '=';
                var known = maskNames ? originals.FirstOrDefault(p => p.Key.StartsWith("[[n", StringComparison.Ordinal) && string.Equals(p.Value, word, StringComparison.OrdinalIgnoreCase)).Key : null;
                text.Append(known ?? word);
            }
            else if (char.IsDigit(c))
            {
                var start = i;
                while (i < line.Length && (char.IsDigit(line[i]) || line[i] == '.'))
                {
                    i++;
                }

                text.Append(keepNumbers ? line[start..i] : "?");
            }
            else
            {
                keepNumbers &= c is '=' or '.';
                text.Append(c);
                i++;
            }
        }

        return text.ToString();
    }

    /// <summary>Wraps content so that nothing inside can close the block.</summary>
    public static string Data(string kind, string content) =>
        $"<data kind=\"{kind}\">\n{content.Replace("</data", "<\\/data", StringComparison.OrdinalIgnoreCase)}\n</data>";
}
