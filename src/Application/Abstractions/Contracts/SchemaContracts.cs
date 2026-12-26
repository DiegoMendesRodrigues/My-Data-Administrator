using MyDataAdministrator.Application.Contracts.Admin;

namespace MyDataAdministrator.Application.Contracts.Schema;

/// <summary>Immutable picture of the structure of a database (ADR-MDA-025); the content of a model file.</summary>
/// <param name="Dialect">Dialect ID of the connector that read it (<c>sqlite</c>, <c>postgresql</c>...).</param>
/// <param name="ServerVersion">Server version, when known.</param>
/// <param name="DatabaseName">Database (or file) name, never an address or a credential.</param>
/// <param name="Tables">Tables, ordered by schema and name.</param>
/// <param name="Warnings">What could not be read or was left out; an incomplete snapshot never reads as "no difference".</param>
public sealed record SchemaSnapshot(
    string Dialect,
    string? ServerVersion,
    string? DatabaseName,
    IReadOnlyList<SchemaTable> Tables,
    IReadOnlyList<SchemaWarning> Warnings);

/// <summary>A table with everything that belongs to it.</summary>
/// <param name="Schema">Schema name; <c>null</c> when the dialect has no schemas.</param>
/// <param name="Name">Table name.</param>
/// <param name="Columns">Columns in ordinal order.</param>
/// <param name="PrimaryKey">Primary key; <c>null</c> when the table has none.</param>
/// <param name="UniqueKeys">Unique constraints (not the primary key).</param>
/// <param name="ForeignKeys">Foreign keys.</param>
/// <param name="Indexes">Indexes that are not the backing index of a key.</param>
/// <param name="Checks">Check constraints.</param>
public sealed record SchemaTable(
    string? Schema,
    string Name,
    IReadOnlyList<SchemaColumn> Columns,
    SchemaKey? PrimaryKey,
    IReadOnlyList<SchemaKey> UniqueKeys,
    IReadOnlyList<SchemaForeignKey> ForeignKeys,
    IReadOnlyList<SchemaIndex> Indexes,
    IReadOnlyList<SchemaCheck> Checks);

/// <summary>A column; <see cref="NativeType"/> is the truth, <see cref="PortableType"/> a best-effort bridge to other dialects.</summary>
/// <param name="Name">Column name.</param>
/// <param name="NativeType">Type exactly as the database reports it.</param>
/// <param name="PortableType">Portable equivalent; <c>null</c> when there is none (RN-MDA-012).</param>
/// <param name="Length">Text or binary length, when fixed.</param>
/// <param name="Precision">Decimal precision.</param>
/// <param name="Scale">Decimal scale.</param>
/// <param name="IsNullable">Whether NULL is accepted.</param>
/// <param name="DefaultValue">Default expression as the catalog returns it; <c>null</c> when none.</param>
/// <param name="IsIdentity">Whether the database generates the value (identity, serial, auto-increment).</param>
public sealed record SchemaColumn(
    string Name,
    string NativeType,
    AdminColumnType? PortableType,
    int? Length,
    int? Precision,
    int? Scale,
    bool IsNullable,
    string? DefaultValue,
    bool IsIdentity);

/// <summary>A primary or unique key.</summary>
/// <param name="Name">Constraint name; <c>null</c> when the database does not name it.</param>
/// <param name="Columns">Column names in key order.</param>
public sealed record SchemaKey(string? Name, IReadOnlyList<string> Columns);

/// <summary>A foreign key.</summary>
/// <param name="Name">Constraint name; <c>null</c> when the database does not name it.</param>
/// <param name="Columns">Columns of this table.</param>
/// <param name="ReferencedSchema">Schema of the referenced table.</param>
/// <param name="ReferencedTable">Referenced table.</param>
/// <param name="ReferencedColumns">Referenced columns, in the order of <paramref name="Columns"/>.</param>
/// <param name="OnDelete">Action on delete: <c>NO ACTION</c>, <c>RESTRICT</c>, <c>CASCADE</c>, <c>SET NULL</c> or <c>SET DEFAULT</c>.</param>
/// <param name="OnUpdate">Action on update, same values.</param>
public sealed record SchemaForeignKey(
    string? Name,
    IReadOnlyList<string> Columns,
    string? ReferencedSchema,
    string ReferencedTable,
    IReadOnlyList<string> ReferencedColumns,
    string OnDelete,
    string OnUpdate);

/// <summary>An index.</summary>
/// <param name="Name">Index name.</param>
/// <param name="Columns">Column names in index order (expressions are not read; see warnings).</param>
/// <param name="IsUnique">Whether the index is unique.</param>
public sealed record SchemaIndex(string Name, IReadOnlyList<string> Columns, bool IsUnique);

/// <summary>A check constraint.</summary>
/// <param name="Name">Constraint name; <c>null</c> when the database does not name it.</param>
/// <param name="Expression">Expression as the catalog returns it.</param>
public sealed record SchemaCheck(string? Name, string Expression);

/// <summary>Something the reader left out or could not read.</summary>
/// <param name="Code">Stable code (<c>schema.checks_not_read</c>, <c>schema.permission</c>...).</param>
/// <param name="Message">Text for the user.</param>
/// <param name="Target">Object concerned, when there is one.</param>
public sealed record SchemaWarning(string Code, string Message, string? Target);

/// <summary>One change of structure that a dialect renders as DDL (ADR-MDA-026). Sprint 28 uses creation; the comparison adds the rest.</summary>
public interface ISchemaChange
{
    /// <summary>The table concerned (for a creation, its full definition).</summary>
    SchemaTable Table { get; }
}

/// <summary>Creates a table with its columns, keys, checks, the foreign keys that can go inline, and its indexes.</summary>
/// <param name="Table">Table to create.</param>
/// <param name="DeferredForeignKeys">Foreign keys left out of the table (they refer to a table created later).</param>
public sealed record CreateTableChange(SchemaTable Table, IReadOnlySet<SchemaForeignKey> DeferredForeignKeys) : ISchemaChange
{
    /// <summary>Creates the table with every foreign key inline.</summary>
    /// <param name="table">Table to create.</param>
    public CreateTableChange(SchemaTable table)
        : this(table, new HashSet<SchemaForeignKey>())
    {
    }

    /// <summary>Checks already written in the dialect of the target (ADR-MDA-073).</summary>
    public IReadOnlyList<string> TranslatedChecks { get; init; } = [];

    /// <summary>Text columns that must compare case and accent sensitive, so that a key holds the same values (SQL Server).</summary>
    public IReadOnlyList<string> CaseSensitiveColumns { get; init; } = [];
}

/// <summary>Adds a foreign key to a table that already exists.</summary>
/// <param name="Table">Table that owns the foreign key.</param>
/// <param name="ForeignKey">Foreign key to add.</param>
public sealed record AddForeignKeyChange(SchemaTable Table, SchemaForeignKey ForeignKey) : ISchemaChange
{
    /// <summary>Whether the rows already there are not checked (PostgreSQL <c>NOT VALID</c>, SQL Server <c>WITH NOCHECK</c>).</summary>
    public bool SkipExisting { get; init; }
}

/// <summary>One statement of a schema script.</summary>
/// <param name="Text">The statement, exactly as it would run.</param>
/// <param name="Target">Table or object it acts on.</param>
/// <param name="Destructive">Whether it drops or loses data.</param>
public sealed record SchemaScriptStatement(string Text, string Target, bool Destructive);

/// <summary>A remark on a script: something translated, dropped or impossible in the target dialect.</summary>
/// <param name="Code">Stable code (<c>ddl.type_no_equivalent</c>...).</param>
/// <param name="Target">Object concerned.</param>
/// <param name="Message">Text for the user.</param>
/// <param name="Blocking">Whether the script cannot be applied as it is (an incompatibility, not a warning).</param>
public sealed record SchemaScriptNote(string Code, string Target, string Message, bool Blocking);

/// <summary>The DDL of one or more changes, with what the dialect could not carry over.</summary>
/// <param name="Statements">Statements in the order they must run.</param>
/// <param name="Notes">Warnings and incompatibilities.</param>
public sealed record SchemaScript(IReadOnlyList<SchemaScriptStatement> Statements, IReadOnlyList<SchemaScriptNote> Notes)
{
    /// <summary>Whether some note blocks the script.</summary>
    public bool HasBlockingNotes => Notes.Any(n => n.Blocking);
}

/// <summary>Drops a table.</summary>
/// <param name="Table">Table to drop, as it is now.</param>
public sealed record DropTableChange(SchemaTable Table) : ISchemaChange;

/// <summary>Adds a column to an existing table.</summary>
/// <param name="Table">The table (desired definition).</param>
/// <param name="Column">Column to add.</param>
public sealed record AddColumnChange(SchemaTable Table, SchemaColumn Column) : ISchemaChange;

/// <summary>Drops a column of an existing table.</summary>
/// <param name="Table">The table (current definition).</param>
/// <param name="Column">Column to drop.</param>
public sealed record DropColumnChange(SchemaTable Table, SchemaColumn Column) : ISchemaChange;

/// <summary>Changes the type, nullability or default of a column.</summary>
/// <param name="Table">The table (desired definition).</param>
/// <param name="Before">The column as it is now.</param>
/// <param name="After">The column as it must become.</param>
/// <param name="Destructive">Whether the change can lose or reject data (a narrower type, NOT NULL over existing rows).</param>
public sealed record AlterColumnChange(SchemaTable Table, SchemaColumn Before, SchemaColumn After, bool Destructive) : ISchemaChange;

/// <summary>Creates an index on an existing table.</summary>
/// <param name="Table">The table.</param>
/// <param name="Index">Index to create.</param>
public sealed record CreateIndexChange(SchemaTable Table, SchemaIndex Index) : ISchemaChange
{
    /// <summary>Whether rows with a NULL in the columns are left out of the index (SQL Server filtered unique index).</summary>
    public bool SkipNulls { get; init; }

    /// <summary>Whether NULL counts as one value (PostgreSQL 15 <c>NULLS NOT DISTINCT</c>).</summary>
    public bool NullsNotDistinct { get; init; }

    /// <summary>Long text columns indexed only by their first characters (MySQL and MariaDB).</summary>
    public IReadOnlyList<string> PrefixColumns { get; init; } = [];
}

/// <summary>Drops an index.</summary>
/// <param name="Table">The table.</param>
/// <param name="Index">Index to drop.</param>
public sealed record DropIndexChange(SchemaTable Table, SchemaIndex Index) : ISchemaChange;

/// <summary>Adds a primary key.</summary>
/// <param name="Table">The table.</param>
/// <param name="Key">Key to add.</param>
public sealed record AddPrimaryKeyChange(SchemaTable Table, SchemaKey Key) : ISchemaChange;

/// <summary>Drops the primary key.</summary>
/// <param name="Table">The table.</param>
/// <param name="Key">Key to drop, as it is now.</param>
public sealed record DropPrimaryKeyChange(SchemaTable Table, SchemaKey Key) : ISchemaChange;

/// <summary>Adds a unique constraint.</summary>
/// <param name="Table">The table.</param>
/// <param name="Key">Constraint to add.</param>
public sealed record AddUniqueChange(SchemaTable Table, SchemaKey Key) : ISchemaChange;

/// <summary>Drops a unique constraint.</summary>
/// <param name="Table">The table.</param>
/// <param name="Key">Constraint to drop, as it is now.</param>
public sealed record DropUniqueChange(SchemaTable Table, SchemaKey Key) : ISchemaChange;

/// <summary>Adds a check constraint.</summary>
/// <param name="Table">The table.</param>
/// <param name="Check">Constraint to add.</param>
public sealed record AddCheckChange(SchemaTable Table, SchemaCheck Check) : ISchemaChange;

/// <summary>Drops a check constraint.</summary>
/// <param name="Table">The table.</param>
/// <param name="Check">Constraint to drop, as it is now.</param>
public sealed record DropCheckChange(SchemaTable Table, SchemaCheck Check) : ISchemaChange;

/// <summary>Drops a foreign key.</summary>
/// <param name="Table">The table that owns it.</param>
/// <param name="ForeignKey">Foreign key to drop, as it is now.</param>
public sealed record DropForeignKeyChange(SchemaTable Table, SchemaForeignKey ForeignKey) : ISchemaChange;

/// <summary>How a result of the comparison must be read.</summary>
public enum SchemaDifferenceClass
{
    /// <summary>The two sides differ and the script changes it.</summary>
    Difference,

    /// <summary>The dialect cannot express the change by script (for example, SQLite cannot alter a column).</summary>
    Incompatibility,

    /// <summary>Something could not be compared (a type with no equivalent, a check across dialects, a part the reader left out).</summary>
    NotVerifiable,
}

/// <summary>One item of the comparison.</summary>
/// <param name="Class">What kind of item it is.</param>
/// <param name="Code">Stable code (<c>table.add</c>, <c>column.type</c>, <c>compare.check_not_verifiable</c>...).</param>
/// <param name="Target">Object concerned (<c>schema.table.column</c>).</param>
/// <param name="Description">Text for the user.</param>
/// <param name="Destructive">Whether applying it drops data or can reject existing rows.</param>
public sealed record SchemaDifference(SchemaDifferenceClass Class, string Code, string Target, string Description, bool Destructive);

/// <summary>Changes in the order they must run, with the remarks of the planning itself.</summary>
/// <param name="Changes">Changes in execution order.</param>
/// <param name="Notes">Remarks (a reference to a table outside the model...).</param>
public sealed record SchemaChangePlan(IReadOnlyList<ISchemaChange> Changes, IReadOnlyList<SchemaScriptNote> Notes);

/// <summary>The result of comparing two models: what differs and the changes that make the current one equal to the desired one.</summary>
/// <param name="Differences">Items, grouped by the user interface.</param>
/// <param name="Plan">Ordered changes.</param>
public sealed record SchemaComparison(IReadOnlyList<SchemaDifference> Differences, SchemaChangePlan Plan);

/// <summary>The comparison with its script for the dialect of the current database.</summary>
/// <param name="Differences">Differences, incompatibilities (including those the dialect found while rendering) and items not verifiable.</param>
/// <param name="Script">The proposed script, in order; never run by the comparison.</param>
public sealed record SchemaPlan(IReadOnlyList<SchemaDifference> Differences, SchemaScript Script)
{
    /// <summary>Whether the two sides are the same (nothing to change and nothing left unchecked is not implied: see <see cref="SchemaDifferenceClass.NotVerifiable"/>).</summary>
    public bool HasNoChanges => Script.Statements.Count == 0 && Differences.All(d => d.Class == SchemaDifferenceClass.NotVerifiable);
}
