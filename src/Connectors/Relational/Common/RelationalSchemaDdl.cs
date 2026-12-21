using System.Text;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>
/// DDL of the changes of structure for one dialect (ADR-MDA-026): <c>CREATE TABLE</c> with columns, identity, defaults, primary,
/// unique and check constraints and the foreign keys that can go inline, then the indexes, and <c>ALTER TABLE ... ADD FOREIGN KEY</c>
/// for the deferred ones. A model read from the same dialect keeps its native types, defaults and checks; from another dialect it goes
/// through the portable types, and what has no equivalent becomes a note (a blocking one when the script would be wrong).
/// Text only, every identifier quoted and validated, no <c>IF NOT EXISTS</c>: the previewed text is the text that runs.
/// </summary>
internal sealed partial class RelationalSchemaDdl(BrowseDialect dialect, AdminFlavor flavor, string dialectId)
{
    private static readonly string[] Actions = ["NO ACTION", "RESTRICT", "CASCADE", "SET NULL", "SET DEFAULT"];

    public Result<SchemaScript> Build(ISchemaChange change, string sourceDialect)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDialect);
        var context = new Context(string.Equals(sourceDialect, dialectId, StringComparison.Ordinal), []);
        return change switch
        {
            CreateTableChange create => CreateTable(create, context),
            AddForeignKeyChange add => AddForeignKey(add, context),
            _ => Error.Validation("ddl.change_unsupported", "This change of structure cannot be rendered yet."),
        };
    }

    private sealed record Context(bool SameDialect, List<SchemaScriptNote> Notes)
    {
        public void Note(string code, string target, string message, bool blocking = false) => Notes.Add(new(code, target, message, blocking));
    }

    private bool SupportsSchemas => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.DuckDb;

    private int MaxName => flavor switch { AdminFlavor.PostgreSql => 63, AdminFlavor.MySql => 64, _ => 128 };

    private static bool ValidName(string? name, int max) =>
        !string.IsNullOrEmpty(name) && name == name.Trim() && !name.Any(char.IsControl) && Encoding.UTF8.GetByteCount(name) <= max;

    private string Table(string? schema, string name, string target, Context context)
    {
        if (schema is null || (!SupportsSchemas && !context.SameDialect))
        {
            if (schema is not null)
            {
                context.Note("ddl.schema_dropped", target, $"The schema '{schema}' does not exist in this dialect; the table is created without it.");
            }

            return dialect.Quote(name);
        }

        return dialect.Quote(schema) + "." + dialect.Quote(name);
    }

    private Result<SchemaScript> CreateTable(CreateTableChange change, Context context)
    {
        var table = change.Table;
        var target = table.Schema is null ? table.Name : $"{table.Schema}.{table.Name}";
        if (!ValidName(table.Name, MaxName) || (table.Schema is not null && !ValidName(table.Schema, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", $"The name of the table '{target}' is empty, has spaces at its ends or control characters, or is too long.");
        }

        if (table.Columns.Count is 0 or > 1_024)
        {
            return Error.Validation("ddl.columns_invalid", $"The table '{target}' needs between 1 and 1024 columns.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var key = table.PrimaryKey?.Columns ?? [];
        var inlineKey = flavor == AdminFlavor.Sqlite && key.Count == 1 && table.Columns.Any(c => c.IsIdentity && c.Name == key[0]);
        var lines = new List<string>();
        foreach (var column in table.Columns)
        {
            if (!ValidName(column.Name, MaxName) || !names.Add(column.Name))
            {
                return Error.Validation("ddl.name_invalid", $"A column of '{target}' has a name that is not valid or is repeated.");
            }

            var line = Column(column, target, key.Contains(column.Name, StringComparer.OrdinalIgnoreCase), inlineKey, context);
            if (line.IsFailure)
            {
                return line.Error!;
            }

            lines.Add(line.Value);
        }

        if (key.Count > 0 && !inlineKey)
        {
            lines.Add(Named(table.PrimaryKey!.Name) + $"PRIMARY KEY ({Columns(key)})");
        }

        foreach (var unique in table.UniqueKeys)
        {
            lines.Add(Named(unique.Name) + $"UNIQUE ({Columns(unique.Columns)})");
        }

        foreach (var foreignKey in table.ForeignKeys.Where(f => !change.DeferredForeignKeys.Contains(f)))
        {
            var clause = ForeignKeyClause(foreignKey, target, context);
            if (clause.IsFailure)
            {
                return clause.Error!;
            }

            lines.Add(clause.Value);
        }

        foreach (var check in table.Checks)
        {
            if (!context.SameDialect)
            {
                context.Note("ddl.check_not_translated", $"{target}.{check.Name}", "A check expression is not translated between dialects; it was left out.", blocking: true);
                continue;
            }

            lines.Add(Named(check.Name) + $"CHECK ({check.Expression})");
        }

        var statements = new List<SchemaScriptStatement>
        {
            new($"CREATE TABLE {Table(table.Schema, table.Name, target, context)} (\n  {string.Join(",\n  ", lines)}\n)", target, false),
        };
        foreach (var index in table.Indexes)
        {
            if (!ValidName(index.Name, MaxName) || index.Columns.Count is 0 or > 32 || index.Columns.Any(c => !ValidName(c, MaxName)))
            {
                return Error.Validation("ddl.name_invalid", $"An index of '{target}' has a name that is not valid.");
            }

            var unique = index.IsUnique ? "UNIQUE " : string.Empty;
            statements.Add(flavor == AdminFlavor.Sqlite
                ? new($"CREATE {unique}INDEX {IndexName(table.Schema, index.Name)} ON {dialect.Quote(table.Name)} ({Columns(index.Columns)})", target, false)
                : new($"CREATE {unique}INDEX {dialect.Quote(index.Name)} ON {Table(table.Schema, table.Name, target, context)} ({Columns(index.Columns)})", target, false));
        }

        return new SchemaScript(statements, context.Notes);
    }

    private string IndexName(string? schema, string name) => schema is null ? dialect.Quote(name) : dialect.Quote(schema) + "." + dialect.Quote(name);

    private Result<SchemaScript> AddForeignKey(AddForeignKeyChange change, Context context)
    {
        var table = change.Table;
        var target = table.Schema is null ? table.Name : $"{table.Schema}.{table.Name}";
        if (flavor == AdminFlavor.Sqlite)
        {
            context.Note("ddl.add_foreign_key_unsupported", target, "SQLite cannot add a foreign key to an existing table; the table has to be rebuilt.", blocking: true);
            return new SchemaScript([], context.Notes);
        }

        var clause = ForeignKeyClause(change.ForeignKey, target, context);
        if (clause.IsFailure)
        {
            return clause.Error!;
        }

        return new SchemaScript([new($"ALTER TABLE {Table(table.Schema, table.Name, target, context)} ADD {clause.Value}", target, false)], context.Notes);
    }

    private Result<string> ForeignKeyClause(SchemaForeignKey foreignKey, string target, Context context)
    {
        var allowed = flavor == AdminFlavor.DuckDb ? new[] { "NO ACTION" } : Actions;
        if (!ValidName(foreignKey.ReferencedTable, MaxName) || foreignKey.Columns.Count is 0 or > 32 || foreignKey.Columns.Count != foreignKey.ReferencedColumns.Count
            || foreignKey.Columns.Concat(foreignKey.ReferencedColumns).Any(c => !ValidName(c, MaxName)) || (foreignKey.Name is not null && !ValidName(foreignKey.Name, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", $"A foreign key of '{target}' has a name or column list that is not valid.");
        }

        var onDelete = Action(foreignKey.OnDelete, allowed, $"{target}.{foreignKey.Name}", "ON DELETE", context);
        var onUpdate = Action(foreignKey.OnUpdate, allowed, $"{target}.{foreignKey.Name}", "ON UPDATE", context);
        // SQLite takes only a bare table name after REFERENCES.
        var referenced = flavor == AdminFlavor.Sqlite
            ? dialect.Quote(foreignKey.ReferencedTable)
            : Table(foreignKey.ReferencedSchema, foreignKey.ReferencedTable, $"{target}.{foreignKey.Name}", context);
        var actions = (onDelete == "NO ACTION" ? string.Empty : $" ON DELETE {onDelete}") + (onUpdate == "NO ACTION" ? string.Empty : $" ON UPDATE {onUpdate}");
        return Named(foreignKey.Name) + $"FOREIGN KEY ({Columns(foreignKey.Columns)}) REFERENCES {referenced} ({Columns(foreignKey.ReferencedColumns)}){actions}";
    }

    private static string Action(string value, string[] allowed, string target, string clause, Context context)
    {
        var action = string.IsNullOrWhiteSpace(value) ? "NO ACTION" : value.Trim().ToUpperInvariant();
        if (!Actions.Contains(action, StringComparer.Ordinal))
        {
            context.Note("ddl.action_unknown", target, $"{clause} {value} is not a known action; NO ACTION was used.");
            return "NO ACTION";
        }

        if (!allowed.Contains(action, StringComparer.Ordinal))
        {
            context.Note("ddl.action_unsupported", target, $"{clause} {action} is not supported in this dialect; NO ACTION was used.");
            return "NO ACTION";
        }

        return action;
    }

    private string Named(string? name) => name is null ? string.Empty : $"CONSTRAINT {dialect.Quote(name)} ";

    private string Columns(IEnumerable<string> columns) => string.Join(", ", columns.Select(dialect.Quote));

    private Result<string> Column(SchemaColumn column, string target, bool inPrimaryKey, bool inlineKey, Context context)
    {
        var where = $"{target}.{column.Name}";
        string type;
        if (context.SameDialect)
        {
            type = column.NativeType;
        }
        else if (column.PortableType is { } portable)
        {
            var rendered = RelationalAdminBuilder.RenderType(
                flavor, new AdminColumnSpec(column.Name, portable, column.Length, column.Precision, column.Scale), []);
            if (rendered.IsFailure)
            {
                context.Note("ddl.type_no_equivalent", where, $"The type {column.NativeType} has no valid equivalent in this dialect.", blocking: true);
                type = column.NativeType;
            }
            else
            {
                type = rendered.Value;
            }
        }
        else
        {
            context.Note("ddl.type_no_equivalent", where, $"The type {column.NativeType} has no equivalent in this dialect.", blocking: true);
            type = column.NativeType;
        }

        var text = new StringBuilder(dialect.Quote(column.Name)).Append(' ');
        if (column.IsIdentity && inlineKey)
        {
            return text.Append("INTEGER PRIMARY KEY").ToString();
        }

        text.Append(type);
        if (column.IsIdentity)
        {
            var identity = flavor switch
            {
                AdminFlavor.PostgreSql => " GENERATED BY DEFAULT AS IDENTITY",
                AdminFlavor.SqlServer => " IDENTITY(1,1)",
                AdminFlavor.MySql => " AUTO_INCREMENT",
                _ => null,
            };
            if (identity is null)
            {
                context.Note("ddl.identity_unsupported", where, "This dialect has no identity column here; the column is created as an ordinary one.");
            }
            else
            {
                text.Append(identity);
            }
        }

        if (!column.IsNullable || inPrimaryKey)
        {
            text.Append(" NOT NULL");
        }

        if (column.DefaultValue is { Length: > 0 } defaultValue)
        {
            var rendered = Default(defaultValue, context);
            if (rendered is null)
            {
                context.Note("ddl.default_not_translated", where, $"The default {defaultValue} is not translated between dialects; it was left out.");
            }
            else
            {
                text.Append(" DEFAULT ").Append(rendered);
            }
        }

        return text.ToString();
    }

    private string? Default(string value, Context context)
    {
        if (!context.SameDialect)
        {
            return Literal().IsMatch(value) ? value : null;
        }

        // MySQL and MariaDB need parentheses around an expression that is not a literal or CURRENT_TIMESTAMP.
        return flavor == AdminFlavor.MySql && !Literal().IsMatch(value) && !value.StartsWith("CURRENT_TIMESTAMP", StringComparison.OrdinalIgnoreCase)
            && !value.StartsWith('(')
            ? $"({value})"
            : value;
    }

    [GeneratedRegex(@"^(-?\d+(\.\d+)?|'([^']|'')*')$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Literal();
}
