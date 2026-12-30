using System.Text;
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
        AdminFlavor.Sqlite => new(["INTEGER", "TEXT", "REAL", "NUMERIC", "BLOB", "INT", "SMALLINT", "BIGINT", "DECIMAL", "DOUBLE", "FLOAT", "BOOLEAN", "CHAR", "VARCHAR", "CLOB", "DATE", "DATETIME"], false, false, true, true, true, true),
        AdminFlavor.PostgreSql => new(["integer", "bigint", "smallint", "serial", "bigserial", "smallserial", "numeric", "decimal", "real", "double precision", "money", "boolean", "varchar", "char", "text", "date", "time", "time with time zone", "timestamp", "timestamptz", "interval", "uuid", "json", "jsonb", "xml", "bytea", "bit", "bit varying", "inet", "cidr", "macaddr", "point", "line", "polygon", "circle", "tsvector", "tsquery"], true, true, true, true, true, false),
        AdminFlavor.SqlServer => new(["int", "bigint", "smallint", "tinyint", "decimal", "numeric", "money", "smallmoney", "float", "real", "bit", "nvarchar", "varchar", "nchar", "char", "ntext", "text", "date", "time", "datetime", "datetime2", "smalldatetime", "datetimeoffset", "uniqueidentifier", "binary", "varbinary", "image", "xml", "rowversion", "sql_variant", "geography", "geometry", "hierarchyid"], false, false, true, true, true, false),
        AdminFlavor.MySql => new(["INT", "BIGINT", "TINYINT", "SMALLINT", "MEDIUMINT", "DECIMAL", "NUMERIC", "FLOAT", "DOUBLE", "BIT", "BOOLEAN", "VARCHAR", "CHAR", "TINYTEXT", "TEXT", "MEDIUMTEXT", "LONGTEXT", "BINARY", "VARBINARY", "TINYBLOB", "BLOB", "MEDIUMBLOB", "LONGBLOB", "DATE", "TIME", "DATETIME", "TIMESTAMP", "YEAR", "JSON", "GEOMETRY", "POINT", "LINESTRING", "POLYGON"], true, true, true, true, true, false),
        AdminFlavor.DuckDb => new(["INTEGER", "BIGINT", "TINYINT", "SMALLINT", "HUGEINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "DECIMAL", "FLOAT", "DOUBLE", "BOOLEAN", "VARCHAR", "BLOB", "BIT", "DATE", "TIME", "TIMESTAMP", "TIMESTAMPTZ", "INTERVAL", "UUID", "JSON"], true, true, false, true, true, false),
        AdminFlavor.Oracle => new(["NUMBER", "INTEGER", "FLOAT", "BINARY_FLOAT", "BINARY_DOUBLE", "VARCHAR2", "NVARCHAR2", "CHAR", "NCHAR", "CLOB", "NCLOB", "BLOB", "RAW", "DATE", "TIMESTAMP", "TIMESTAMP WITH TIME ZONE"], true, true, true, true, true, false),
        AdminFlavor.Firebird => new(["SMALLINT", "INTEGER", "BIGINT", "INT128", "NUMERIC", "DECIMAL", "FLOAT", "DOUBLE PRECISION", "DECFLOAT", "BOOLEAN", "CHAR", "VARCHAR", "BLOB SUB_TYPE TEXT", "BLOB", "DATE", "TIME", "TIMESTAMP", "TIME WITH TIME ZONE", "TIMESTAMP WITH TIME ZONE"], true, true, true, true, true, false),
        AdminFlavor.Db2 => new(["SMALLINT", "INTEGER", "BIGINT", "DECIMAL", "DECFLOAT", "REAL", "DOUBLE", "BOOLEAN", "CHAR", "VARCHAR", "CLOB", "GRAPHIC", "VARGRAPHIC", "DBCLOB", "BINARY", "VARBINARY", "BLOB", "DATE", "TIME", "TIMESTAMP", "XML"], true, true, true, true, true, false),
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

        if (flavor == AdminFlavor.Db2 && design.ColumnComments.Values.Append(design.Comment).Any(c => c is not null && Encoding.UTF8.GetByteCount(c) > 254))
        {
            return Error.Validation("ddl.comment_too_long", "Db2 keeps descriptions of up to 254 bytes.");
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

    // What the user typed (types, defaults, checks) is checked like in a new table; what came from the catalog is not.
    private Result<SchemaScript> EditTable(EditTableChange edit, Context context)
    {
        var statements = new List<SchemaScriptStatement>();
        foreach (var change in edit.Changes)
        {
            switch (change)
            {
                case AddColumnChange add when !TypeText().IsMatch(add.Column.NativeType):
                    return Error.Validation("ddl.type_invalid", $"The type of the column '{add.Column.Name}' is not valid.");
                case AlterColumnChange alter when alter.After.NativeType != alter.Before.NativeType && !TypeText().IsMatch(alter.After.NativeType):
                    return Error.Validation("ddl.type_invalid", $"The type of the column '{alter.After.Name}' is not valid.");
                case AddColumnChange { Column.DefaultValue: { Length: > 0 } value } when !IsExpression(value):
                case AlterColumnChange { After.DefaultValue: { Length: > 0 } changed } altered when changed != altered.Before.DefaultValue && !IsExpression(changed):
                case AddCheckChange check when !IsExpression(check.Check.Expression):
                    return Error.Validation("ddl.expression_invalid", "A default or check expression is not valid.");
            }

            var built = Render(change, new Context(context.SameDialect, []));
            if (built.IsFailure)
            {
                return built;
            }

            statements.AddRange(built.Value.Statements);
            context.Notes.AddRange(built.Value.Notes);
        }

        if (flavor == AdminFlavor.MySql && statements.Count > 1)
        {
            statements = Combined(edit.Table, statements, context);
        }

        return new SchemaScript(statements, context.Notes);
    }

    // MySQL and MariaDB have no transaction for DDL, but one ALTER TABLE is all or nothing: a dropped key is never left dropped.
    private List<SchemaScriptStatement> Combined(SchemaTable table, List<SchemaScriptStatement> statements, Context context)
    {
        var name = TableOf(table, context);
        var alter = $"ALTER TABLE {name} ";
        var parts = new List<string>();
        foreach (var text in statements.Select(s => s.Text))
        {
            if (text.StartsWith(alter, StringComparison.Ordinal))
            {
                parts.Add(text[alter.Length..]);
            }
            else if (text.StartsWith("DROP INDEX ", StringComparison.Ordinal) && text.EndsWith(" ON " + name, StringComparison.Ordinal))
            {
                parts.Add(text[..^(name.Length + 4)]);
            }
            else if (IndexStatementParts().Match(text) is { Success: true } index)
            {
                parts.Add($"ADD {index.Groups[1].Value}INDEX {index.Groups[2].Value} {index.Groups[4].Value}");
            }
            else
            {
                return statements;
            }
        }

        return [new(alter + string.Join(",\n    ", parts), Target(table), statements.Any(s => s.Destructive))];
    }

    [GeneratedRegex(@"^CREATE (UNIQUE )?INDEX (`(?:[^`]|``)+`) ON (.+?) (\(.+\))$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IndexStatementParts();

    private Result<SchemaScript> RenameColumn(RenameColumnChange rename, Context context)
    {
        var target = Target(rename.Table);
        if (!ValidName(rename.NewName, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"A column of '{target}' has a name that is not valid.");
        }

        var table = TableOf(rename.Table, context);
        var (from, to) = (dialect.Quote(rename.Column), dialect.Quote(rename.NewName));
        var text = flavor switch
        {
            AdminFlavor.SqlServer => $"EXEC sp_rename {Quoted($"{table}.{from}")}, {Quoted(rename.NewName)}, 'COLUMN'",
            AdminFlavor.Firebird => $"ALTER TABLE {table} ALTER COLUMN {from} TO {to}",
            _ => $"ALTER TABLE {table} RENAME COLUMN {from} TO {to}",
        };
        return One(text, rename.Table, destructive: false, context);
    }

    // Keys and indexes get names of their own (names are shared by the schema); foreign keys point elsewhere and stay out.
    private Result<SchemaScript> CopyTable(CopyTableChange copy, Context context)
    {
        var source = copy.Table;
        var name = copy.NewName.Trim();
        var indexes = source.Indexes.Select((index, i) =>
        {
            var renamed = $"ix_{name}_{i + 1}";
            return index with { Name = renamed.Length > 60 ? renamed[^60..] : renamed };
        }).ToList();
        var table = source with
        {
            Name = name,
            PrimaryKey = source.PrimaryKey is { } key ? key with { Name = null } : null,
            UniqueKeys = [.. source.UniqueKeys.Select(u => u with { Name = null })],
            ForeignKeys = [],
            Indexes = indexes,
            Checks = [.. source.Checks.Select(k => k with { Name = null })],
        };
        var built = CreateTable(new CreateTableChange(table), context);
        if (built.IsFailure || !copy.WithData)
        {
            return built;
        }

        var target = Target(table);
        if (flavor == AdminFlavor.SqlServer && source.Columns.Any(c => c.IsIdentity))
        {
            context.Note("ddl.copy_identity", target, "SQL Server does not take the values of an identity column; copy only the structure.", blocking: true);
        }

        var columns = string.Join(", ", source.Columns.Select(c => dialect.Quote(c.Name)));
        var statements = built.Value.Statements.ToList();
        statements.Add(new($"INSERT INTO {TableOf(table, context)} ({columns}) SELECT {columns} FROM {TableOf(source, context)}", target, false));
        return new SchemaScript(statements, context.Notes);
    }

    public Result<string> Template(SqlTemplateKind kind, SchemaTable table)
    {
        var context = new Context(true, []);
        var name = TableOf(table, context);
        var all = table.Columns.Select(c => dialect.Quote(c.Name)).ToList();
        var key = table.PrimaryKey?.Columns ?? [];
        var keys = key.Select(dialect.Quote).ToList();
        var others = table.Columns.Where(c => !key.Contains(c.Name)).Select(c => dialect.Quote(c.Name)).ToList();
        if (others.Count == 0)
        {
            others = all;
        }

        var where = keys.Count > 0 ? string.Join(" AND ", keys.Select(c => $"{c} = {Marker(c)}")) : $"{all[0]} = {Marker(all[0])}";
        var columns = string.Join(", ", all);
        var values = string.Join(", ", all.Select(Marker));
        var assignments = string.Join(",\n    ", others.Select(c => $"{c} = {Marker(c)}"));
        return kind switch
        {
            SqlTemplateKind.Select => $"SELECT {columns}\nFROM {name};",
            SqlTemplateKind.Insert => $"INSERT INTO {name} ({columns})\nVALUES ({values});",
            SqlTemplateKind.Update => $"UPDATE {name}\nSET {assignments}\nWHERE {where};",
            SqlTemplateKind.Delete => $"DELETE FROM {name}\nWHERE {where};",
            SqlTemplateKind.Merge when keys.Count > 0 => Upsert(name, all, keys, others, columns, values),
            SqlTemplateKind.Trigger => $"CREATE TRIGGER {dialect.Quote(table.Name + "_trigger")}\nAFTER INSERT ON {name}\nBEGIN\n    -- comandos\nEND;",
            SqlTemplateKind.View => $"CREATE VIEW {dialect.Quote(table.Name + "_view")} AS\nSELECT {columns}\nFROM {name};",
            _ => Error.Unsupported("sql.template_unsupported", "This command needs a primary key in the table."),
        };
    }

    private static string Marker(string column) => ":" + new string([.. column.Trim('"', '`', '[', ']').Select(c => char.IsLetterOrDigit(c) ? c : '_')]);

    private Result<string> Upsert(string name, List<string> all, List<string> keys, List<string> others, string columns, string values)
    {
        switch (flavor)
        {
            case AdminFlavor.MySql:
                return $"INSERT INTO {name} ({columns})\nVALUES ({values})\nON DUPLICATE KEY UPDATE\n    {string.Join(",\n    ", others.Select(c => $"{c} = VALUES({c})"))};";
            case AdminFlavor.Sqlite or AdminFlavor.DuckDb:
                return $"INSERT INTO {name} ({columns})\nVALUES ({values})\nON CONFLICT ({string.Join(", ", keys)}) DO UPDATE SET\n    "
                    + string.Join(",\n    ", others.Select(c => $"{c} = excluded.{c}")) + ";";
            case AdminFlavor.SqlServer or AdminFlavor.PostgreSql or AdminFlavor.Oracle or AdminFlavor.Firebird:
                var from = flavor == AdminFlavor.Oracle ? " FROM dual" : flavor == AdminFlavor.Firebird ? " FROM RDB$DATABASE" : string.Empty;
                var source = $"SELECT {string.Join(", ", all.Select(c => $"{Marker(c)} AS {c}"))}{from}";
                var alias = flavor == AdminFlavor.Oracle ? " " : " AS ";
                return $"MERGE INTO {name}{alias}t\nUSING ({source}){alias}s\nON ({string.Join(" AND ", keys.Select(c => $"t.{c} = s.{c}"))})\n"
                    + $"WHEN MATCHED THEN UPDATE SET {string.Join(", ", others.Select(c => $"{(flavor == AdminFlavor.PostgreSql ? string.Empty : "t.")}{c} = s.{c}"))}\n"
                    + $"WHEN NOT MATCHED THEN INSERT ({columns}) VALUES ({string.Join(", ", all.Select(c => "s." + c))});" + ";";
            default:
                return Error.Unsupported("sql.template_unsupported", "This database has no MERGE.");
        }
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
