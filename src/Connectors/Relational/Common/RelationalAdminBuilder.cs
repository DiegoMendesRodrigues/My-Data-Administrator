using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.Connectors.Relational;

/// <summary>Where the dialects of the administrative scripts differ.</summary>
public enum AdminFlavor
{
    /// <summary>SQLite.</summary>
    Sqlite,

    /// <summary>PostgreSQL.</summary>
    PostgreSql,

    /// <summary>DuckDB.</summary>
    DuckDb,

    /// <summary>SQL Server.</summary>
    SqlServer,

    /// <summary>MySQL and MariaDB.</summary>
    MySql,

    /// <summary>Oracle Database.</summary>
    Oracle,

    /// <summary>Firebird.</summary>
    Firebird,

    /// <summary>IBM Db2 (LUW) and Informix, whose catalogs and scripts differ from the others.</summary>
    Db2,
}

/// <summary>
/// Scripts of the administrative actions (ADR-MDA-020): plain text, no parameters, every identifier quoted by the dialect and
/// validated first, and no <c>IF EXISTS</c>, <c>CASCADE</c> or online options. The text the user previews is the text that runs.
/// </summary>
public sealed partial class RelationalAdminBuilder(BrowseDialect dialect, AdminFlavor flavor, string? dialectId = null) : IAdminActionProvider
{
    private readonly RelationalSchemaDdl _schemaDdl = new(dialect, flavor, dialectId ?? DefaultId(flavor));
    private readonly string _dialectId = dialectId ?? DefaultId(flavor);

    /// <summary>Notes the dialects attach to a preview.</summary>
    public const string NoteSqliteTruncate = "sqlite_truncate_is_delete";

    /// <summary>The database has no TRUNCATE: the rows go with DELETE.</summary>
    public const string NoteTruncateIsDelete = "truncate_is_delete";

    /// <summary>MySQL and MariaDB commit the statement at once.</summary>
    public const string NoteImplicitCommit = "implicit_commit";

    /// <summary>The tool does not update views or procedures that use the table.</summary>
    public const string NoteRenameDependents = "rename_dependents";

    /// <summary>A quoted name with capitals differs from the unquoted one.</summary>
    public const string NoteCaseSensitive = "case_sensitive";

    /// <summary>The type has no time zone offset in this dialect.</summary>
    public const string NoteNoOffset = "no_offset";

    /// <summary>DuckDB's vacuum only refreshes the statistics.</summary>
    public const string NoteVacuumStatisticsOnly = "vacuum_statistics_only";

    /// <summary>Whether a PostgreSQL dialect has <c>VACUUM</c>; a service without it turns this off.</summary>
    public bool Vacuum { get; init; } = true;

    /// <inheritdoc />
    public bool SupportsVacuumTable => Vacuum && flavor is AdminFlavor.PostgreSql or AdminFlavor.DuckDb;

    /// <inheritdoc />
    public bool SupportsVacuumDatabase => Vacuum && flavor is AdminFlavor.PostgreSql or AdminFlavor.DuckDb or AdminFlavor.Sqlite;

    /// <inheritdoc />
    public Result<AdminScript> Build(AdminActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var vacuum = flavor == AdminFlavor.DuckDb ? "VACUUM ANALYZE" : "VACUUM";
        if (request.Kind == AdminActionKind.VacuumDatabase)
        {
            // There is no target object: the name only says which connection is being asked about.
            return SupportsVacuumDatabase
                ? new AdminScript(vacuum, false, request.Name ?? string.Empty, flavor == AdminFlavor.DuckDb ? [NoteVacuumStatisticsOnly] : [])
                : Error.Unsupported("admin.vacuum_unsupported", "This database has no vacuum.");
        }

        if (request.Kind == AdminActionKind.CreateSchema)
        {
            return CreateSchema(request);
        }

        if (request.Kind == AdminActionKind.CreateSequence)
        {
            return CreateSequence(request);
        }

        if (!RelationalObjectId.TryParse(request.TargetObjectId, out var target))
        {
            return Error.Validation("admin.target_invalid", "The target object is not valid.");
        }

        var notes = new List<string>();
        return request.Kind switch
        {
            AdminActionKind.CreateTable => CreateTable(request, target, notes),
            AdminActionKind.RenameTable => RenameTable(request, target, notes),
            AdminActionKind.AlterSequence => AlterSequence(request, target, notes),
            AdminActionKind.TruncateTable => OnTable(target, notes, t => flavor is AdminFlavor.Sqlite or AdminFlavor.Firebird ? "DELETE FROM " + t : flavor == AdminFlavor.Db2 ? "TRUNCATE TABLE " + t + " IMMEDIATE" : "TRUNCATE TABLE " + t, destructive: true,
                note: flavor == AdminFlavor.Sqlite ? NoteSqliteTruncate : flavor == AdminFlavor.Firebird ? NoteTruncateIsDelete : flavor is AdminFlavor.MySql or AdminFlavor.Oracle ? NoteImplicitCommit : null),
            AdminActionKind.DropTable => OnTable(target, notes, t => "DROP TABLE " + t, destructive: true, note: flavor is AdminFlavor.MySql or AdminFlavor.Oracle ? NoteImplicitCommit : null),
            AdminActionKind.DropSchema => DropSchema(target),
            AdminActionKind.DropView => DropView(target, notes),
            AdminActionKind.DropObject => DropObject(target, null, notes),
            AdminActionKind.RefreshMaterializedView => RefreshView(target, notes),
            AdminActionKind.CreateIndex => CreateIndex(request, target, notes),
            AdminActionKind.DropIndex => DropIndex(request, target, notes),
            AdminActionKind.VacuumTable when SupportsVacuumTable => OnTable(target, notes, t => vacuum + " " + t, destructive: false,
                note: flavor == AdminFlavor.DuckDb ? NoteVacuumStatisticsOnly : null),
            AdminActionKind.VacuumTable => Error.Unsupported("admin.vacuum_unsupported", "This database has no vacuum of a table."),
            _ => Error.Validation("admin.action_invalid", "The action is not valid."),
        };
    }

    /// <inheritdoc />
    public TableDesignerProfile? DesignerProfile => _schemaDdl.DesignerProfile;

    /// <inheritdoc />
    public Result<SchemaScript> BuildSchemaScript(ISchemaChange change, string sourceDialect) => _schemaDdl.Build(change, sourceDialect);

    /// <inheritdoc />
    public Result<DatabaseCommand> BuildSchemaProbe(SchemaProbe probe) => _schemaDdl.Probe(probe);

    /// <inheritdoc />
    public Result<string> BuildStatementTemplate(SqlTemplateKind kind, SchemaTable table) => _schemaDdl.Template(kind, table);

    private static string DefaultId(AdminFlavor flavor) => flavor switch
    {
        AdminFlavor.Sqlite => "sqlite",
        AdminFlavor.PostgreSql => "postgresql",
        AdminFlavor.DuckDb => "duckdb",
        AdminFlavor.SqlServer => "sqlserver",
        AdminFlavor.Oracle => "oracle",
        AdminFlavor.Firebird => "firebird",
        AdminFlavor.Db2 => "db2",
        _ => "mysql",
    };

    private int MaxName => flavor switch
    {
        AdminFlavor.PostgreSql => 63,
        AdminFlavor.MySql => 64,
        AdminFlavor.Firebird => 63,
        _ => 128,
    };

    private Result<string> Name(string? name)
    {
        if (string.IsNullOrEmpty(name) || name != name.Trim() || name.Any(char.IsControl)
            || Encoding.UTF8.GetByteCount(name) > MaxName || name.Contains('\0', StringComparison.Ordinal))
        {
            return Error.Validation("admin.name_invalid", "The name is empty, has spaces at its ends or control characters, or is too long.");
        }

        return name;
    }

    private string Qualified(RelationalObjectId id) => string.Join('.', id.Parts.Select(dialect.Quote));

    private Result<AdminScript> OnTable(RelationalObjectId target, List<string> notes, Func<string, string> text, bool destructive, string? note)
    {
        if (target.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("admin.target_invalid", "The action needs a table.");
        }

        if (note is not null)
        {
            notes.Add(note);
        }

        return new AdminScript(text(Qualified(target)), destructive, string.Join('.', target.Parts), notes);
    }

    /// <inheritdoc />
    public bool SupportsSchemas => flavor is AdminFlavor.PostgreSql or AdminFlavor.SqlServer or AdminFlavor.DuckDb or AdminFlavor.Db2;

    private static Error NoSchemas() =>
        Error.Unsupported("admin.schema_unsupported", "This database has no schema to create or drop apart from the database or the user.");

    private Result<AdminScript> CreateSchema(AdminActionRequest request)
    {
        if (!SupportsSchemas)
        {
            return NoSchemas();
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        return new AdminScript("CREATE SCHEMA " + dialect.Quote(name.Value), false, name.Value, []);
    }

    // No CASCADE: the server refuses a schema that still has objects (ADR-MDA-093).
    private Result<AdminScript> DropSchema(RelationalObjectId target)
    {
        if (!SupportsSchemas)
        {
            return NoSchemas();
        }

        if (target.Kind != DatabaseObjectKind.Schema)
        {
            return Error.Validation("admin.target_invalid", "The action needs a schema.");
        }

        var text = "DROP SCHEMA " + Qualified(target) + (flavor == AdminFlavor.Db2 ? " RESTRICT" : string.Empty);
        return new AdminScript(text, true, string.Join('.', target.Parts), []);
    }

    private Result<AdminScript> DropView(RelationalObjectId target, List<string> notes)
    {
        if (target.Kind is not (DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView))
        {
            return Error.Validation("admin.target_invalid", "The action needs a view.");
        }

        if (flavor is AdminFlavor.MySql or AdminFlavor.Oracle)
        {
            notes.Add(NoteImplicitCommit);
        }

        // A materialized query table of Db2 is dropped as the table it is.
        var keyword = target.Kind != DatabaseObjectKind.MaterializedView ? "DROP VIEW "
            : flavor == AdminFlavor.Db2 ? "DROP TABLE " : "DROP MATERIALIZED VIEW ";
        return new AdminScript(keyword + Qualified(target), true, string.Join('.', target.Parts), notes);
    }

    private Result<AdminScript> CreateTable(AdminActionRequest request, RelationalObjectId target, List<string> notes)
    {
        if (target.Kind != DatabaseObjectKind.Schema)
        {
            return Error.Validation("admin.target_invalid", "A table is created in a schema or database.");
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        if (request.Columns is not { Count: > 0 } columns || columns.Count > 1_024)
        {
            return Error.Validation("admin.columns_invalid", "A table needs at least one column.");
        }

        var definitions = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            var columnName = Name(column.Name);
            if (columnName.IsFailure || !seen.Add(column.Name))
            {
                return Error.Validation("admin.columns_invalid", "A column name is not valid or is repeated.");
            }

            var type = TypeOf(column, notes);
            if (type.IsFailure)
            {
                return type.Error!;
            }

            definitions.Add($"{dialect.Quote(column.Name)} {type.Value}{(column.Nullable && !column.PrimaryKey ? string.Empty : " NOT NULL")}");
        }

        var key = columns.Where(c => c.PrimaryKey).Select(c => dialect.Quote(c.Name)).ToArray();
        if (key.Length > 0)
        {
            definitions.Add($"PRIMARY KEY ({string.Join(", ", key)})");
        }

        var table = Qualified(target) + "." + dialect.Quote(name.Value);
        if (flavor == AdminFlavor.PostgreSql && (name.Value.Any(char.IsUpper) || columns.Any(c => c.Name.Any(char.IsUpper))))
        {
            notes.Add(NoteCaseSensitive);
        }

        var text = $"CREATE TABLE {table} ({string.Join(", ", definitions)})";
        return new AdminScript(text, false, string.Join('.', target.Parts.Append(name.Value)), notes);
    }

    private Result<string> TypeOf(AdminColumnSpec column, List<string> notes) => RenderType(flavor, column, notes);

    /// <summary>The portable type of a column in the dialect (shared with the schema scripts).</summary>
    internal static Result<string> RenderType(AdminFlavor flavor, AdminColumnSpec column, List<string> notes)
    {
        if (flavor == AdminFlavor.Oracle)
        {
            return RenderOracleType(column);
        }

        if (flavor == AdminFlavor.Firebird)
        {
            return RenderFirebirdType(column);
        }

        if (flavor == AdminFlavor.Db2)
        {
            return RenderDb2Type(column, notes);
        }

        string Fixed(string sqlite, string pg, string duck, string mssql, string mysql) => flavor switch
        {
            AdminFlavor.Sqlite => sqlite,
            AdminFlavor.PostgreSql => pg,
            AdminFlavor.DuckDb => duck,
            AdminFlavor.SqlServer => mssql,
            _ => mysql,
        };

        switch (column.Type)
        {
            case AdminColumnType.Integer:
                return Fixed("INTEGER", "integer", "INTEGER", "int", "INT");
            case AdminColumnType.BigInteger:
                return Fixed("INTEGER", "bigint", "BIGINT", "bigint", "BIGINT");
            case AdminColumnType.Decimal:
                var precision = column.Precision ?? 18;
                var scale = column.Scale ?? 2;
                if (precision is < 1 or > 38 || scale < 0 || scale > precision)
                {
                    return Error.Validation("admin.type_invalid", "The decimal precision or scale is not valid.");
                }

                var decimalType = flavor == AdminFlavor.Sqlite ? "NUMERIC" : "DECIMAL";
                return string.Create(CultureInfo.InvariantCulture, $"{decimalType}({precision},{scale})");
            case AdminColumnType.Double:
                return Fixed("REAL", "double precision", "DOUBLE", "float", "DOUBLE");
            case AdminColumnType.Text:
                if (column.Length is { } length)
                {
                    var max = flavor switch { AdminFlavor.SqlServer => 4_000, AdminFlavor.MySql => 16_000, _ => 1_000_000 };
                    if (length < 1 || length > max)
                    {
                        return Error.Validation("admin.type_invalid", "The text length is not valid.");
                    }

                    return flavor switch
                    {
                        AdminFlavor.Sqlite => "TEXT",
                        AdminFlavor.PostgreSql => string.Create(CultureInfo.InvariantCulture, $"varchar({length})"),
                        AdminFlavor.DuckDb => string.Create(CultureInfo.InvariantCulture, $"VARCHAR({length})"),
                        AdminFlavor.SqlServer => string.Create(CultureInfo.InvariantCulture, $"nvarchar({length})"),
                        _ => string.Create(CultureInfo.InvariantCulture, $"VARCHAR({length})"),
                    };
                }

                return Fixed("TEXT", "text", "VARCHAR", "nvarchar(max)", "TEXT");
            case AdminColumnType.Boolean:
                return Fixed("INTEGER", "boolean", "BOOLEAN", "bit", "BOOLEAN");
            case AdminColumnType.Date:
                return Fixed("TEXT", "date", "DATE", "date", "DATE");
            case AdminColumnType.DateTime:
                return Fixed("TEXT", "timestamp", "TIMESTAMP", "datetime2", "DATETIME(6)");
            case AdminColumnType.DateTimeOffset:
                if (flavor == AdminFlavor.MySql)
                {
                    notes.Add(NoteNoOffset);
                }

                return Fixed("TEXT", "timestamptz", "TIMESTAMPTZ", "datetimeoffset", "DATETIME(6)");
            case AdminColumnType.Guid:
                return Fixed("TEXT", "uuid", "UUID", "uniqueidentifier", "CHAR(36)");
            case AdminColumnType.Binary:
                return Fixed("BLOB", "bytea", "BLOB", "varbinary(max)", "BLOB");
            default:
                return Error.Validation("admin.type_invalid", "The column type is not valid.");
        }
    }

    private static Result<string> RenderFirebirdType(AdminColumnSpec column)
    {
        switch (column.Type)
        {
            case AdminColumnType.Integer:
                return "INTEGER";
            case AdminColumnType.BigInteger:
                return "BIGINT";
            case AdminColumnType.Decimal:
                var precision = column.Precision ?? 18;
                var scale = column.Scale ?? 2;
                return precision is < 1 or > 38 || scale < 0 || scale > precision
                    ? Error.Validation("admin.type_invalid", "The decimal precision or scale is not valid.")
                    : string.Create(CultureInfo.InvariantCulture, $"DECIMAL({precision},{scale})");
            case AdminColumnType.Double:
                return "DOUBLE PRECISION";
            case AdminColumnType.Text:
                if (column.Length is { } length)
                {
                    return length is < 1 or > 8_191
                        ? Error.Validation("admin.type_invalid", "The text length is not valid.")
                        : string.Create(CultureInfo.InvariantCulture, $"VARCHAR({length})");
                }

                return "BLOB SUB_TYPE TEXT";
            case AdminColumnType.Boolean:
                return "BOOLEAN";
            case AdminColumnType.Date:
                return "DATE";
            case AdminColumnType.DateTime:
                return "TIMESTAMP";
            case AdminColumnType.DateTimeOffset:
                return "TIMESTAMP WITH TIME ZONE";
            case AdminColumnType.Guid:
                return "CHAR(16) CHARACTER SET OCTETS";
            case AdminColumnType.Binary:
                return "BLOB SUB_TYPE BINARY";
            default:
                return Error.Validation("admin.type_invalid", "The column type is not valid.");
        }
    }

    private static Result<string> RenderDb2Type(AdminColumnSpec column, List<string> notes)
    {
        switch (column.Type)
        {
            case AdminColumnType.Integer:
                return "INTEGER";
            case AdminColumnType.BigInteger:
                return "BIGINT";
            case AdminColumnType.Decimal:
                var precision = column.Precision ?? 18;
                var scale = column.Scale ?? 2;
                return precision is < 1 or > 31 || scale < 0 || scale > precision
                    ? Error.Validation("admin.type_invalid", "The decimal precision or scale is not valid.")
                    : string.Create(CultureInfo.InvariantCulture, $"DECIMAL({precision},{scale})");
            case AdminColumnType.Double:
                return "DOUBLE";
            case AdminColumnType.Text:
                if (column.Length is { } length)
                {
                    return length is < 1 or > 32_672
                        ? Error.Validation("admin.type_invalid", "The text length is not valid.")
                        : string.Create(CultureInfo.InvariantCulture, $"VARCHAR({length})");
                }

                return "CLOB(1M)";
            case AdminColumnType.Boolean:
                return "SMALLINT";
            case AdminColumnType.Date:
                return "DATE";
            case AdminColumnType.DateTime:
                return "TIMESTAMP(6)";
            case AdminColumnType.DateTimeOffset:
                notes.Add(NoteNoOffset);
                return "TIMESTAMP(6)";
            case AdminColumnType.Guid:
                return "CHAR(36)";
            case AdminColumnType.Binary:
                return "BLOB(1M)";
            default:
                return Error.Validation("admin.type_invalid", "The column type is not valid.");
        }
    }

    private static Result<string> RenderOracleType(AdminColumnSpec column)
    {
        switch (column.Type)
        {
            case AdminColumnType.Integer:
                return "NUMBER(10)";
            case AdminColumnType.BigInteger:
                return "NUMBER(19)";
            case AdminColumnType.Decimal:
                var precision = column.Precision ?? 18;
                var scale = column.Scale ?? 2;
                return precision is < 1 or > 38 || scale < 0 || scale > precision
                    ? Error.Validation("admin.type_invalid", "The decimal precision or scale is not valid.")
                    : string.Create(CultureInfo.InvariantCulture, $"NUMBER({precision},{scale})");
            case AdminColumnType.Double:
                return "BINARY_DOUBLE";
            case AdminColumnType.Text:
                if (column.Length is { } length)
                {
                    return length is < 1 or > 4_000
                        ? Error.Validation("admin.type_invalid", "The text length is not valid.")
                        : string.Create(CultureInfo.InvariantCulture, $"VARCHAR2({length} CHAR)");
                }

                return "CLOB";
            case AdminColumnType.Boolean:
                return "NUMBER(1)";
            case AdminColumnType.Date:
                return "DATE";
            case AdminColumnType.DateTime:
                return "TIMESTAMP(6)";
            case AdminColumnType.DateTimeOffset:
                return "TIMESTAMP(6) WITH TIME ZONE";
            case AdminColumnType.Guid:
                return "RAW(16)";
            case AdminColumnType.Binary:
                return "BLOB";
            default:
                return Error.Validation("admin.type_invalid", "The column type is not valid.");
        }
    }

    private Result<AdminScript> RenameTable(AdminActionRequest request, RelationalObjectId target, List<string> notes)
    {
        if (target.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("admin.target_invalid", "The action needs a table.");
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        if (flavor == AdminFlavor.Firebird)
        {
            return Error.Unsupported("admin.rename_unsupported", "Firebird has no statement to rename a table.");
        }

        var parent = string.Join('.', target.Parts.Take(target.Parts.Count - 1).Select(dialect.Quote));
        string text;
        switch (flavor)
        {
            case AdminFlavor.SqlServer:
                // sp_rename takes strings: the old name as a quoted identifier inside a string, the new one bare.
                text = $"EXEC sp_rename N'{Qualified(target).Replace("'", "''", StringComparison.Ordinal)}', N'{name.Value.Replace("'", "''", StringComparison.Ordinal)}'";
                notes.Add(NoteRenameDependents);
                break;
            case AdminFlavor.MySql:
                text = $"RENAME TABLE {Qualified(target)} TO {parent}.{dialect.Quote(name.Value)}";
                notes.Add(NoteImplicitCommit);
                notes.Add(NoteRenameDependents);
                break;
            case AdminFlavor.Db2:
                // The new name is never qualified: the table stays in its schema.
                text = $"RENAME TABLE {Qualified(target)} TO {dialect.Quote(name.Value)}";
                notes.Add(NoteRenameDependents);
                break;
            default:
                text = $"ALTER TABLE {Qualified(target)} RENAME TO {dialect.Quote(name.Value)}";
                notes.Add(NoteRenameDependents);
                break;
        }

        if (flavor == AdminFlavor.PostgreSql && name.Value.Any(char.IsUpper))
        {
            notes.Add(NoteCaseSensitive);
        }

        return new AdminScript(text, false, string.Join('.', target.Parts), notes);
    }

    private Result<AdminScript> CreateIndex(AdminActionRequest request, RelationalObjectId target, List<string> notes)
    {
        if (target.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("admin.target_invalid", "An index is created on a table.");
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        if (request.IndexColumns is not { Count: > 0 } columns || columns.Count > 32 || columns.Distinct(StringComparer.Ordinal).Count() != columns.Count
            || columns.Any(c => Name(c).IsFailure))
        {
            return Error.Validation("admin.columns_invalid", "An index needs one or more distinct columns.");
        }

        var list = string.Join(", ", columns.Select(dialect.Quote));
        var unique = request.Unique ? "UNIQUE " : string.Empty;
        var index = flavor is AdminFlavor.Sqlite or AdminFlavor.Oracle or AdminFlavor.Firebird or AdminFlavor.Db2
            ? string.Join('.', target.Parts.Take(target.Parts.Count - 1).Select(dialect.Quote).Append(dialect.Quote(name.Value)))
            : dialect.Quote(name.Value);
        var onTable = flavor == AdminFlavor.Sqlite ? dialect.Quote(target.Parts[^1]) : Qualified(target);
        if (flavor == AdminFlavor.PostgreSql && name.Value.Any(char.IsUpper))
        {
            notes.Add(NoteCaseSensitive);
        }

        return new AdminScript($"CREATE {unique}INDEX {index} ON {onTable} ({list})", false, string.Join('.', target.Parts), notes);
    }

    private Result<AdminScript> DropIndex(AdminActionRequest request, RelationalObjectId target, List<string> notes)
    {
        if (target.Kind != DatabaseObjectKind.Table)
        {
            return Error.Validation("admin.target_invalid", "An index is dropped through its table.");
        }

        var name = Name(request.Name);
        if (name.IsFailure)
        {
            return name.Error!;
        }

        var schema = string.Join('.', target.Parts.Take(target.Parts.Count - 1).Select(dialect.Quote));
        var text = flavor switch
        {
            AdminFlavor.SqlServer or AdminFlavor.MySql => $"DROP INDEX {dialect.Quote(name.Value)} ON {Qualified(target)}",
            AdminFlavor.Firebird => $"DROP INDEX {dialect.Quote(name.Value)}",
            _ => $"DROP INDEX {schema}.{dialect.Quote(name.Value)}",
        };
        if (flavor == AdminFlavor.MySql)
        {
            notes.Add(NoteImplicitCommit);
        }

        return new AdminScript(text, true, string.Join('.', target.Parts.Append(name.Value)), notes);
    }
}
