using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

// The table designer (ADR-MDA-060): the user types types, defaults and checks, so they are checked before they go into the script.
internal sealed partial class RelationalSchemaDdl
{
    public TableDesignerProfile? DesignerProfile => flavor switch
    {
        AdminFlavor.Sqlite => new(["INTEGER", "TEXT", "REAL", "NUMERIC", "BLOB"], false, false, true, true, true, true, true),
        AdminFlavor.PostgreSql => new(["integer", "bigint", "numeric", "double precision", "varchar", "text", "boolean", "date", "timestamp", "timestamptz", "uuid", "jsonb", "bytea"], true, true, true, true, true, true, false),
        AdminFlavor.SqlServer => new(["int", "bigint", "decimal", "float", "nvarchar", "varchar", "bit", "date", "datetime2", "datetimeoffset", "uniqueidentifier", "varbinary"], false, false, true, true, true, true, false),
        AdminFlavor.MySql => new(["INT", "BIGINT", "DECIMAL", "DOUBLE", "VARCHAR", "TEXT", "BOOLEAN", "DATE", "DATETIME", "TIMESTAMP", "CHAR", "BLOB", "JSON"], true, true, true, true, true, true, false),
        AdminFlavor.DuckDb => new(["INTEGER", "BIGINT", "DECIMAL", "DOUBLE", "VARCHAR", "BOOLEAN", "DATE", "TIMESTAMP", "TIMESTAMPTZ", "UUID", "BLOB"], true, true, false, true, true, true, false),
        AdminFlavor.Oracle => new(["NUMBER", "VARCHAR2", "CHAR", "CLOB", "DATE", "TIMESTAMP", "BLOB", "BINARY_DOUBLE"], true, true, true, true, true, true, false),
        _ => null,
    };

    private Result<SchemaScript> Design(DesignTableChange design, Context context)
    {
        if (DesignerProfile is not { } profile)
        {
            return Error.Unsupported("ddl.design_unsupported", "Creating tables is not available for this database.");
        }

        var table = design.Table;
        foreach (var column in table.Columns)
        {
            if (!TypeText().IsMatch(column.NativeType))
            {
                return Error.Validation("ddl.type_invalid", $"The type of the column '{column.Name}' is not valid.");
            }

            if (column.DefaultValue is { Length: > 0 } value && !IsExpression(value))
            {
                return Error.Validation("ddl.expression_invalid", $"The default of the column '{column.Name}' is not valid.");
            }
        }

        if (table.Checks.Any(c => !IsExpression(c.Expression)))
        {
            return Error.Validation("ddl.expression_invalid", "A check expression is not valid.");
        }

        var built = CreateTable(new CreateTableChange(table), context);
        if (built.IsFailure)
        {
            return built;
        }

        var statements = built.Value.Statements.ToList();
        var target = Target(table);
        var comments = design.ColumnComments.Where(c => !string.IsNullOrWhiteSpace(c.Value)).ToDictionary(c => c.Key, c => c.Value);
        if ((comments.Count > 0 && !profile.ColumnComment) || (!string.IsNullOrWhiteSpace(design.Comment) && !profile.TableComment))
        {
            context.Note("ddl.comment_unsupported", target, "This database does not keep descriptions; remove them.", blocking: true);
        }
        else if (flavor == AdminFlavor.MySql)
        {
            // MySQL keeps the descriptions inside CREATE TABLE.
            var lines = statements[0].Text.Split('\n').ToList();
            for (var i = 0; i < table.Columns.Count; i++)
            {
                if (comments.TryGetValue(table.Columns[i].Name, out var comment))
                {
                    var line = lines[i + 1];
                    var comma = line.EndsWith(',') ? "," : string.Empty;
                    lines[i + 1] = line.TrimEnd(',') + " COMMENT " + Quoted(comment) + comma;
                }
            }

            var suffix = string.IsNullOrWhiteSpace(design.Comment) ? string.Empty : " COMMENT=" + Quoted(design.Comment);
            statements[0] = statements[0] with { Text = string.Join('\n', lines) + suffix };
        }
        else
        {
            var name = Table(table.Schema, table.Name, target, context);
            if (!string.IsNullOrWhiteSpace(design.Comment))
            {
                statements.Add(new($"COMMENT ON TABLE {name} IS {Quoted(design.Comment)}", target, false));
            }

            foreach (var column in table.Columns.Where(c => comments.ContainsKey(c.Name)))
            {
                statements.Add(new($"COMMENT ON COLUMN {name}.{dialect.Quote(column.Name)} IS {Quoted(comments[column.Name])}", target, false));
            }
        }

        if (design.Strict && profile.Strict)
        {
            statements[0] = statements[0] with { Text = statements[0].Text + " STRICT" };
        }

        return new SchemaScript(statements, context.Notes);
    }

    private string Quoted(string text) => new SqlLiteralFormatter(dialect).FormatLiteral(text, out _);

    // One expression: no statement separator, no comment, and every parenthesis and quote closed.
    private static bool IsExpression(string text)
    {
        if (text.Length > 4_000 || text.Contains(';', StringComparison.Ordinal) || text.Contains("--", StringComparison.Ordinal)
            || text.Contains("/*", StringComparison.Ordinal) || text.Contains('\0', StringComparison.Ordinal) || text.Contains('\\', StringComparison.Ordinal))
        {
            return false;
        }

        var depth = 0;
        var quote = '\0';
        foreach (var c in text)
        {
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
                continue;
            }

            if (c is '\'' or '"' or '`')
            {
                quote = c;
            }
            else if (c == '(')
            {
                depth++;
            }
            else if (c == ')' && --depth < 0)
            {
                return false;
            }
        }

        return depth == 0 && quote == '\0';
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_ ]{0,63}(\(\s*(\d{1,7}|max)(\s*,\s*\d{1,3})?\s*\))?(\[\])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TypeText();
}
