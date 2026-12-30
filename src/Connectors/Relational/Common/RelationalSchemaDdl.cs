using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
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
        // Db2 was never run against a real server: only the table designer writes for it, not comparison and synchronization.
        if (flavor == AdminFlavor.Db2 && change is not (DesignTableChange or EditTableChange or RenameColumnChange or CopyTableChange))
        {
            return Error.Unsupported("ddl.db2_unsupported", "Schema scripts for Db2 are not available: the DDL was not validated against a real server.");
        }

        // A designed table is always written in the connected dialect.
        var context = new Context(change is DesignTableChange or EditTableChange or RenameColumnChange or CopyTableChange || string.Equals(sourceDialect, dialectId, StringComparison.Ordinal), []);
        return Render(change, context);
    }

    private Result<SchemaScript> Render(ISchemaChange change, Context context)
    {
        return change switch
        {
            CreateTableChange create => CreateTable(create, context),
            DesignTableChange design => Design(design, context),
            EditTableChange additions => EditTable(additions, context),
            CopyTableChange copy => CopyTable(copy, context),
            RenameColumnChange rename => RenameColumn(rename, context),
            AddForeignKeyChange add => AddForeignKey(add, context),
            DropTableChange drop => One($"DROP TABLE {Table(drop.Table.Schema, drop.Table.Name, Target(drop.Table), context)}", drop.Table, destructive: true, context),
            AddColumnChange add => AddColumn(add, context),
            DropColumnChange drop when flavor == AdminFlavor.Db2 => DropDb2Column(drop, context),
            DropColumnChange drop => One($"ALTER TABLE {TableOf(drop.Table, context)} {(flavor == AdminFlavor.Firebird ? "DROP" : "DROP COLUMN")} {dialect.Quote(drop.Column.Name)}", drop.Table, destructive: true, context),
            AlterColumnChange alter => AlterColumn(alter, context),
            CreateIndexChange create => CreateIndex(create.Table, create.Index, context,
                create.SkipNulls && flavor == AdminFlavor.SqlServer, create.NullsNotDistinct && flavor == AdminFlavor.PostgreSql,
                flavor == AdminFlavor.MySql ? create.PrefixColumns : []),
            DropIndexChange drop => DropIndex(drop, context),
            AddPrimaryKeyChange add => AddKey(add.Table, add.Key, "PRIMARY KEY", context),
            DropPrimaryKeyChange drop => DropPrimaryKey(drop, context),
            AddUniqueChange add => AddKey(add.Table, add.Key, "UNIQUE", context),
            DropUniqueChange drop => DropNamed(drop.Table, drop.Key.Name, flavor == AdminFlavor.MySql ? "DROP INDEX" : "DROP CONSTRAINT", "unique constraints", context),
            AddCheckChange add => AddCheck(add, context),
            DropCheckChange drop => DropNamed(drop.Table, drop.Check.Name, flavor == AdminFlavor.MySql && dialectId == "mysql" ? "DROP CHECK" : "DROP CONSTRAINT", "check constraints", context),
            DropForeignKeyChange drop => DropNamed(drop.Table, drop.ForeignKey.Name, flavor == AdminFlavor.MySql ? "DROP FOREIGN KEY" : "DROP CONSTRAINT", "foreign keys", context),
            _ => Error.Validation("ddl.change_unsupported", "This change of structure cannot be rendered yet."),
        };
    }

    private sealed record Context(bool SameDialect, List<SchemaScriptNote> Notes)
    {
        public void Note(string code, string target, string message, bool blocking = false) => Notes.Add(new(code, target, message, blocking));
    }

    private bool SupportsSchemas => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.DuckDb or AdminFlavor.Oracle;

    private int MaxName => flavor switch { AdminFlavor.PostgreSql or AdminFlavor.Firebird => 63, AdminFlavor.MySql => 64, _ => 128 };

    private static bool ValidName(string? name, int max) =>
        !string.IsNullOrEmpty(name) && name == name.Trim() && !name.Any(char.IsControl) && Encoding.UTF8.GetByteCount(name) <= max;

    private static string Target(SchemaTable table) => table.Schema is null ? table.Name : $"{table.Schema}.{table.Name}";

    private string TableOf(SchemaTable table, Context context) => Table(table.Schema, table.Name, Target(table), context);

    private static bool IsDefaultSchema(string schema) =>
        schema.Equals("public", StringComparison.OrdinalIgnoreCase) || schema.Equals("dbo", StringComparison.OrdinalIgnoreCase) || schema.Equals("main", StringComparison.OrdinalIgnoreCase);

    private Result<SchemaScript> One(string text, SchemaTable table, bool destructive, Context context) =>
        new SchemaScript([new(text, Target(table), destructive)], context.Notes);

    private Result<SchemaScript> Unsupported(string code, SchemaTable table, string message, Context context)
    {
        context.Note(code, Target(table), message, blocking: true);
        return new SchemaScript([], context.Notes);
    }

    private string Table(string? schema, string name, string target, Context context)
    {
        if (schema is not null && !context.SameDialect && IsDefaultSchema(schema))
        {
            return dialect.Quote(name);
        }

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

            var collation = flavor is AdminFlavor.SqlServer or AdminFlavor.MySql && change.CaseSensitiveColumns.Contains(column.Name, StringComparer.Ordinal);
            var line = Column(column, target, key.Contains(column.Name, StringComparer.OrdinalIgnoreCase), inlineKey, context, collation);
            if (line.IsFailure)
            {
                return line.Error!;
            }

            lines.Add(line.Value);
        }

        if (key.Count > 0 && !inlineKey)
        {
            lines.Add(Inline(table.PrimaryKey!.Name, context) + $"PRIMARY KEY ({Columns(key)})");
        }

        foreach (var unique in table.UniqueKeys)
        {
            lines.Add(Inline(unique.Name, context) + $"UNIQUE ({Columns(unique.Columns)})");
        }

        foreach (var foreignKey in table.ForeignKeys.Where(f => !change.DeferredForeignKeys.Contains(f)))
        {
            var clause = ForeignKeyClause(context.SameDialect ? foreignKey : foreignKey with { Name = null }, target, context);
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

            lines.Add(Inline(check.Name, context) + $"CHECK ({check.Expression})");
        }

        lines.AddRange(change.TranslatedChecks.Select(c => $"CHECK ({c})"));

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

            statements.Add(IndexStatement(table, index, target, context));
        }

        return new SchemaScript(statements, context.Notes);
    }

    private Result<SchemaScript> CreateIndex(
        SchemaTable table, SchemaIndex index, Context context, bool skipNulls, bool nullsNotDistinct, IReadOnlyList<string> prefix)
    {
        var target = Target(table);
        if (!ValidName(index.Name, MaxName) || index.Columns.Count is 0 or > 32 || index.Columns.Any(c => !ValidName(c, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", $"An index of '{target}' has a name that is not valid.");
        }

        var statement = IndexStatement(table, index, target, context, prefix);
        if (skipNulls)
        {
            statement = statement with { Text = statement.Text + " WHERE " + string.Join(" AND ", index.Columns.Select(c => dialect.Quote(c) + " IS NOT NULL")) };
        }

        if (nullsNotDistinct)
        {
            statement = statement with { Text = statement.Text + " NULLS NOT DISTINCT" };
        }

        return new SchemaScript([statement], context.Notes);
    }

    private SchemaScriptStatement IndexStatement(SchemaTable table, SchemaIndex index, string target, Context context, IReadOnlyList<string>? prefix = null)
    {
        var unique = index.IsUnique ? "UNIQUE " : string.Empty;
        return flavor == AdminFlavor.Sqlite
            ? new($"CREATE {unique}INDEX {IndexName(table.Schema, IndexNameOf(table, index, context))} ON {dialect.Quote(table.Name)} ({Columns(index.Columns)})", target, false)
            : new($"CREATE {unique}INDEX {(flavor == AdminFlavor.Db2 ? IndexName(table.Schema, IndexNameOf(table, index, context)) : dialect.Quote(IndexNameOf(table, index, context)))} ON {Table(table.Schema, table.Name, target, context)} ({IndexColumns(index.Columns, prefix)})", target, false);
    }

    // MySQL indexes a long text only by its first characters.
    private string IndexColumns(IReadOnlyList<string> columns, IReadOnlyList<string>? prefix) => string.Join(", ", columns.Select(c =>
        prefix?.Contains(c, StringComparer.OrdinalIgnoreCase) == true ? dialect.Quote(c) + "(255)" : dialect.Quote(c)));

    private Result<SchemaScript> DropIndex(DropIndexChange drop, Context context)
    {
        if (!ValidName(drop.Index.Name, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"The index of '{Target(drop.Table)}' has a name that is not valid.");
        }

        var text = flavor is AdminFlavor.SqlServer or AdminFlavor.MySql
            ? $"DROP INDEX {dialect.Quote(drop.Index.Name)} ON {TableOf(drop.Table, context)}"
            : $"DROP INDEX {IndexName(drop.Table.Schema, drop.Index.Name)}";
        return One(text, drop.Table, destructive: true, context);
    }

    private Result<SchemaScript> AddColumn(AddColumnChange add, Context context)
    {
        var target = Target(add.Table);
        if (!ValidName(add.Column.Name, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"A column of '{target}' has a name that is not valid.");
        }

        if (flavor == AdminFlavor.Sqlite && !add.Column.IsNullable && add.Column.DefaultValue is null)
        {
            return Unsupported("ddl.add_column_unsupported", add.Table, $"SQLite cannot add the NOT NULL column {add.Column.Name} without a default; the table has to be rebuilt.", context);
        }

        var line = Column(add.Column, target, inPrimaryKey: false, inlineKey: false, context);
        if (line.IsFailure)
        {
            return line.Error!;
        }

        var keyword = flavor is AdminFlavor.SqlServer or AdminFlavor.Oracle or AdminFlavor.Firebird ? "ADD" : "ADD COLUMN";
        var risky = !add.Column.IsNullable && add.Column.DefaultValue is null && !add.Column.IsIdentity;
        return One($"ALTER TABLE {TableOf(add.Table, context)} {keyword} {line.Value}", add.Table, destructive: risky, context);
    }

    private string TypeOfColumn(SchemaColumn column, Context context)
    {
        if (context.SameDialect || column.PortableType is null)
        {
            return column.NativeType;
        }

        var rendered = RelationalAdminBuilder.RenderType(
            flavor, new AdminColumnSpec(column.Name, column.PortableType.Value, column.Length, column.Precision, column.Scale), []);
        return rendered.IsSuccess ? rendered.Value : column.NativeType;
    }

    private Result<SchemaScript> AlterColumn(AlterColumnChange alter, Context context)
    {
        var target = Target(alter.Table);
        var column = alter.After;
        var name = dialect.Quote(column.Name);
        var table = TableOf(alter.Table, context);
        if (!ValidName(column.Name, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"A column of '{target}' has a name that is not valid.");
        }

        if (flavor == AdminFlavor.Sqlite)
        {
            return Unsupported("ddl.alter_column_unsupported", alter.Table, $"SQLite cannot alter the column {column.Name}; the table has to be rebuilt.", context);
        }

        if (!context.SameDialect && column.PortableType is null)
        {
            return Unsupported("ddl.type_no_equivalent", alter.Table, $"The type {column.NativeType} of {column.Name} has no equivalent in this dialect.", context);
        }

        var type = TypeOfColumn(column, context);
        var typeChanged = !string.Equals(type, alter.Before.NativeType, StringComparison.OrdinalIgnoreCase);
        var nullChanged = alter.Before.IsNullable != column.IsNullable;
        var defaultText = column.DefaultValue is { Length: > 0 } d ? Default(d, context) : null;
        var defaultChanged = !string.Equals(defaultText, alter.Before.DefaultValue, StringComparison.OrdinalIgnoreCase);
        var statements = new List<SchemaScriptStatement>();
        void Add(string text) => statements.Add(new($"ALTER TABLE {table} {text}", target, alter.Destructive));
        switch (flavor)
        {
            case AdminFlavor.MySql:
                var line = Column(column, target, inPrimaryKey: false, inlineKey: false, context);
                if (line.IsFailure)
                {
                    return line.Error!;
                }

                if (typeChanged || (alter.Before.IsNullable && !column.IsNullable))
                {
                    context.Note("ddl.mysql_truncation", target, $"Without strict mode, the server may cut or replace values of {column.Name} to fit; check the data first.");
                }

                Add($"MODIFY COLUMN {line.Value}");
                break;
            case AdminFlavor.Oracle:
                if (typeChanged)
                {
                    Add($"MODIFY {name} {type}");
                }

                if (nullChanged)
                {
                    Add($"MODIFY {name} {(column.IsNullable ? "NULL" : "NOT NULL")}");
                }

                if (defaultChanged)
                {
                    Add(defaultText is null ? $"MODIFY {name} DEFAULT NULL" : $"MODIFY {name} DEFAULT {defaultText}");
                }

                break;
            case AdminFlavor.SqlServer:
                if (defaultChanged)
                {
                    return Unsupported("ddl.alter_default_unsupported", alter.Table,
                        $"SQL Server keeps a default as a named constraint; changing the default of {column.Name} needs that name and is not supported by the script.", context);
                }

                if (typeChanged || nullChanged)
                {
                    Add($"ALTER COLUMN {name} {type} {(column.IsNullable ? "NULL" : "NOT NULL")}");
                }

                break;
            default:
                if (typeChanged)
                {
                    Add(flavor is AdminFlavor.DuckDb or AdminFlavor.Db2 ? $"ALTER COLUMN {name} SET DATA TYPE {type}" : $"ALTER COLUMN {name} TYPE {type}");
                }

                // Db2 leaves the table waiting for a REORG after these; the script does not run one.
                if (flavor == AdminFlavor.Db2 && (nullChanged || (typeChanged && !WidensText(alter.Before.NativeType, column.NativeType))))
                {
                    ReorgRequired(alter.Table, column.Name, context);
                }

                if (nullChanged)
                {
                    Add($"ALTER COLUMN {name} {(column.IsNullable ? "DROP" : "SET")} NOT NULL");
                }

                if (defaultChanged)
                {
                    Add(defaultText is null ? $"ALTER COLUMN {name} DROP DEFAULT" : $"ALTER COLUMN {name} SET DEFAULT {defaultText}");
                }

                break;
        }

        return new SchemaScript(statements, context.Notes);
    }

    private Result<SchemaScript> DropDb2Column(DropColumnChange drop, Context context)
    {
        ReorgRequired(drop.Table, drop.Column.Name, context);
        return One($"ALTER TABLE {TableOf(drop.Table, context)} DROP COLUMN {dialect.Quote(drop.Column.Name)}", drop.Table, destructive: true, context);
    }

    private static void ReorgRequired(SchemaTable table, string column, Context context) => context.Note(
        "ddl.db2_reorg_required", $"{Target(table)}.{column}",
        "Db2 would leave the table waiting for a REORG after this change; make it in the SQL editor and run the REORG.", blocking: true);

    // A longer VARCHAR or VARGRAPHIC is the one change of type that needs no REORG.
    private static bool WidensText(string before, string after)
    {
        var (from, to) = (TextLength().Match(before), TextLength().Match(after));
        return from.Success && to.Success && from.Groups[1].Value.Equals(to.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(from.Groups[2].Value, out var shorter) && int.TryParse(to.Groups[2].Value, out var longer) && longer >= shorter;
    }

    [GeneratedRegex(@"^\s*(VARCHAR|VARGRAPHIC)\s*\((\d{1,9})\)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TextLength();

    private Result<SchemaScript> AddKey(SchemaTable table, SchemaKey key, string kind, Context context)
    {
        var target = Target(table);
        if (key.Columns.Count is 0 or > 32 || key.Columns.Any(c => !ValidName(c, MaxName)) || (key.Name is not null && !ValidName(key.Name, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", $"A key of '{target}' has a name or column list that is not valid.");
        }

        if (flavor == AdminFlavor.Sqlite || (flavor == AdminFlavor.DuckDb && kind == "UNIQUE"))
        {
            return Unsupported("ddl.add_constraint_unsupported", table, $"This dialect cannot add a {kind.ToLowerInvariant()} constraint to an existing table.", context);
        }

        var name = kind == "PRIMARY KEY" && flavor == AdminFlavor.MySql ? string.Empty : Named(key.Name, context);
        return One($"ALTER TABLE {TableOf(table, context)} ADD {name}{kind} ({Columns(key.Columns)})", table, destructive: false, context);
    }

    private Result<SchemaScript> DropPrimaryKey(DropPrimaryKeyChange drop, Context context) =>
        flavor == AdminFlavor.MySql
            ? One($"ALTER TABLE {TableOf(drop.Table, context)} DROP PRIMARY KEY", drop.Table, destructive: true, context)
            : DropNamed(drop.Table, drop.Key.Name, "DROP CONSTRAINT", "primary keys", context);

    private Result<SchemaScript> DropNamed(SchemaTable table, string? name, string clause, string what, Context context)
    {
        if (flavor is AdminFlavor.Sqlite or AdminFlavor.DuckDb)
        {
            return Unsupported("ddl.drop_constraint_unsupported", table, $"This dialect cannot drop {what} from an existing table.", context);
        }

        if (name is null)
        {
            return Unsupported("ddl.constraint_unnamed", table, $"A constraint without a name cannot be dropped in this dialect.", context);
        }

        if (!ValidName(name, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"A constraint of '{Target(table)}' has a name that is not valid.");
        }

        return One($"ALTER TABLE {TableOf(table, context)} {clause} {dialect.Quote(name)}", table, destructive: true, context);
    }

    private Result<SchemaScript> AddCheck(AddCheckChange add, Context context)
    {
        if (flavor is AdminFlavor.Sqlite or AdminFlavor.DuckDb)
        {
            return Unsupported("ddl.add_constraint_unsupported", add.Table, "This dialect cannot add a check constraint to an existing table.", context);
        }

        if (!context.SameDialect)
        {
            return Unsupported("ddl.check_not_translated", add.Table, "A check expression is not translated between dialects.", context);
        }

        if (add.Check.Name is not null && !ValidName(add.Check.Name, MaxName))
        {
            return Error.Validation("ddl.name_invalid", $"A check of '{Target(add.Table)}' has a name that is not valid.");
        }

        return One($"ALTER TABLE {TableOf(add.Table, context)} ADD {Named(add.Check.Name, context)}CHECK ({add.Check.Expression})", add.Table, destructive: false, context);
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

        var existing = change.SkipExisting && flavor == AdminFlavor.SqlServer ? "WITH NOCHECK " : string.Empty;
        var later = !change.SkipExisting ? string.Empty : flavor switch
        {
            AdminFlavor.PostgreSql => " NOT VALID",
            AdminFlavor.Oracle => " ENABLE NOVALIDATE",
            _ => string.Empty,
        };
        return new SchemaScript([new($"ALTER TABLE {Table(table.Schema, table.Name, target, context)} {existing}ADD {clause.Value}{later}", target, false)], context.Notes);
    }

    private Result<string> ForeignKeyClause(SchemaForeignKey foreignKey, string target, Context context)
    {
        var allowed = flavor switch
        {
            AdminFlavor.DuckDb => new[] { "NO ACTION" },
            AdminFlavor.Oracle => ["NO ACTION", "CASCADE", "SET NULL"],
            AdminFlavor.Firebird or AdminFlavor.SqlServer => ["NO ACTION", "CASCADE", "SET NULL", "SET DEFAULT"],

            // The parser takes SET DEFAULT, but InnoDB rejects the table.
            AdminFlavor.MySql or AdminFlavor.Db2 => ["NO ACTION", "RESTRICT", "CASCADE", "SET NULL"],
            _ => Actions,
        };

        // Oracle has no ON UPDATE clause.
        var allowedOnUpdate = flavor switch
        {
            AdminFlavor.Oracle => ["NO ACTION"],
            AdminFlavor.Db2 => ["NO ACTION", "RESTRICT"],
            _ => allowed,
        };
        if (!ValidName(foreignKey.ReferencedTable, MaxName) || foreignKey.Columns.Count is 0 or > 32 || foreignKey.Columns.Count != foreignKey.ReferencedColumns.Count
            || foreignKey.Columns.Concat(foreignKey.ReferencedColumns).Any(c => !ValidName(c, MaxName)) || (foreignKey.Name is not null && !ValidName(foreignKey.Name, MaxName)))
        {
            return Error.Validation("ddl.name_invalid", $"A foreign key of '{target}' has a name or column list that is not valid.");
        }

        var onDelete = Action(foreignKey.OnDelete, allowed, $"{target}.{foreignKey.Name}", "ON DELETE", context);
        var onUpdate = Action(foreignKey.OnUpdate, allowedOnUpdate, $"{target}.{foreignKey.Name}", "ON UPDATE", context);
        // SQLite takes only a bare table name after REFERENCES.
        var referenced = flavor == AdminFlavor.Sqlite
            ? dialect.Quote(foreignKey.ReferencedTable)
            : Table(foreignKey.ReferencedSchema, foreignKey.ReferencedTable, $"{target}.{foreignKey.Name}", context);
        var actions = (onDelete == "NO ACTION" ? string.Empty : $" ON DELETE {onDelete}") + (onUpdate == "NO ACTION" ? string.Empty : $" ON UPDATE {onUpdate}");
        return Named(foreignKey.Name, context) + $"FOREIGN KEY ({Columns(foreignKey.Columns)}) REFERENCES {referenced} ({Columns(foreignKey.ReferencedColumns)}){actions}";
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

    // Every MySQL primary key is called PRIMARY, which another database accepts only once.
    private string Named(string? name, Context context) =>
        name is null || (!context.SameDialect && name.Equals("PRIMARY", StringComparison.OrdinalIgnoreCase)) ? string.Empty : $"CONSTRAINT {dialect.Quote(name)} ";

    // A new table of another dialect leaves every constraint unnamed: names are unique per table in some databases and per
    // schema in others, so the target chooses its own.
    private string Inline(string? name, Context context) => context.SameDialect ? Named(name, context) : string.Empty;

    // An index name is prefixed with its table for the same reason.
    private string IndexNameOf(SchemaTable table, SchemaIndex index, Context context)
    {
        if (context.SameDialect || index.Name.StartsWith(table.Name + "_", StringComparison.OrdinalIgnoreCase))
        {
            return index.Name;
        }

        var name = $"{table.Name}_{index.Name}";
        if (ValidName(name, MaxName))
        {
            return name;
        }

        var suffix = "_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
        var head = name;
        while (Encoding.UTF8.GetByteCount(head) > MaxName - suffix.Length)
        {
            head = head[..^1];
        }

        return head.TrimEnd() + suffix;
    }

    private string Columns(IEnumerable<string> columns) => string.Join(", ", columns.Select(dialect.Quote));

    private Result<string> Column(SchemaColumn column, string target, bool inPrimaryKey, bool inlineKey, Context context, bool caseSensitive = false)
    {
        var where = $"{target}.{column.Name}";
        string type;
        if (context.SameDialect)
        {
            type = column.NativeType;
        }
        else if (column.PortableType is { } portable)
        {
            if (column.NativeType.Contains("unsigned", StringComparison.OrdinalIgnoreCase))
            {
                // A generated number cannot be a decimal here; bigint keeps every value the sequence will reach.
                if (column.IsIdentity && portable == AdminColumnType.Decimal)
                {
                    portable = AdminColumnType.BigInteger;
                }

                context.Note("ddl.unsigned_converted", where, $"The type {column.NativeType} was converted to a signed type that holds its values; negative values are no longer refused.");
            }

            var rendered = RelationalAdminBuilder.RenderType(
                flavor, new AdminColumnSpec(column.Name, portable, column.Length, column.Precision, column.Scale), []);
            if (rendered.IsFailure)
            {
                context.Note("ddl.type_no_equivalent", where, $"The type {column.NativeType} has no valid equivalent in this dialect.", blocking: true);
                type = column.NativeType;
            }
            else
            {
                // TEXT and BLOB of MySQL stop at 64 KiB, which would refuse values the source holds.
                type = flavor == AdminFlavor.MySql && column.Length is null && portable is AdminColumnType.Text or AdminColumnType.Binary
                    ? portable == AdminColumnType.Text ? "LONGTEXT" : "LONGBLOB"
                    : rendered.Value;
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
        if (caseSensitive)
        {
            text.Append(flavor == AdminFlavor.MySql ? " CHARACTER SET utf8mb4 COLLATE utf8mb4_bin" : " COLLATE Latin1_General_100_BIN2");
        }

        if (column.IsIdentity)
        {
            var identity = flavor switch
            {
                AdminFlavor.PostgreSql => " GENERATED BY DEFAULT AS IDENTITY",
                AdminFlavor.SqlServer => " IDENTITY(1,1)",
                AdminFlavor.MySql => " AUTO_INCREMENT",
                AdminFlavor.Oracle or AdminFlavor.Firebird or AdminFlavor.Db2 => " GENERATED BY DEFAULT AS IDENTITY",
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

        // Oracle wants DEFAULT before NOT NULL; the other dialects accept either order.
        void AppendDefault()
        {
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
        }

        if (flavor is AdminFlavor.Oracle or AdminFlavor.Firebird)
        {
            AppendDefault();
        }

        if (!column.IsNullable || inPrimaryKey)
        {
            text.Append(" NOT NULL");
        }

        if (flavor is not (AdminFlavor.Oracle or AdminFlavor.Firebird))
        {
            AppendDefault();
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
