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
/// <param name="Table">The table concerned (for a creation, its full definition).</param>
public abstract record SchemaChange(SchemaTable Table);

/// <summary>Creates a table with its columns, keys, checks, the foreign keys that can go inline, and its indexes.</summary>
/// <param name="Table">Table to create.</param>
/// <param name="DeferredForeignKeys">Foreign keys left out of the table (they refer to a table created later).</param>
public sealed record CreateTableChange(SchemaTable Table, IReadOnlySet<SchemaForeignKey> DeferredForeignKeys) : SchemaChange(Table)
{
    /// <summary>Creates the table with every foreign key inline.</summary>
    /// <param name="table">Table to create.</param>
    public CreateTableChange(SchemaTable table)
        : this(table, new HashSet<SchemaForeignKey>())
    {
    }
}

/// <summary>Adds a foreign key to a table that already exists.</summary>
/// <param name="Table">Table that owns the foreign key.</param>
/// <param name="ForeignKey">Foreign key to add.</param>
public sealed record AddForeignKeyChange(SchemaTable Table, SchemaForeignKey ForeignKey) : SchemaChange(Table);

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
