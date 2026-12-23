using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Contracts.TableDesign;

/// <summary>
/// A new table as drawn in the table designer (ADR-MDA-060). Types, defaults and checks are text of the connected dialect.
/// </summary>
/// <param name="Table">The table.</param>
/// <param name="Comment">Description of the table, or <c>null</c>.</param>
/// <param name="ColumnComments">Description by column name.</param>
/// <param name="Strict">SQLite strict typing.</param>
public sealed record DesignTableChange(SchemaTable Table, string? Comment, IReadOnlyDictionary<string, string> ColumnComments, bool Strict)
    : ISchemaChange;

/// <summary>Changes to a table that exists, rendered one after the other in the order given (ADR-MDA-062).</summary>
/// <param name="Table">The table as it was read.</param>
/// <param name="Changes">What to add, change, rename or drop.</param>
public sealed record EditTableChange(SchemaTable Table, IReadOnlyList<ISchemaChange> Changes) : ISchemaChange;

/// <summary>Gives a column of an existing table another name.</summary>
/// <param name="Table">The table.</param>
/// <param name="Column">The name it has.</param>
/// <param name="NewName">The name it gets.</param>
public sealed record RenameColumnChange(SchemaTable Table, string Column, string NewName) : ISchemaChange;

/// <summary>A new table with the structure of an existing one and, optionally, its rows (ADR-MDA-062).</summary>
/// <param name="Table">The table copied.</param>
/// <param name="NewName">Name of the copy, in the same schema.</param>
/// <param name="WithData">Whether the rows are copied too.</param>
public sealed record CopyTableChange(SchemaTable Table, string NewName, bool WithData) : ISchemaChange;

/// <summary>The command a user starts from for a table; values are markers to fill in, never data.</summary>
public enum SqlTemplateKind
{
    /// <summary>SELECT of every column.</summary>
    Select,

    /// <summary>INSERT.</summary>
    Insert,

    /// <summary>UPDATE by the primary key.</summary>
    Update,

    /// <summary>DELETE by the primary key.</summary>
    Delete,

    /// <summary>MERGE, or the upsert of the database.</summary>
    Merge,

    /// <summary>A trigger of the table.</summary>
    Trigger,

    /// <summary>A view over the table.</summary>
    View,
}

/// <summary>What the table designer offers for one dialect.</summary>
/// <param name="Types">Type names to choose from; the user may type another.</param>
/// <param name="TableComment">Whether a table has a description.</param>
/// <param name="ColumnComment">Whether a column has a description.</param>
/// <param name="Identity">Whether there is an automatic increment.</param>
/// <param name="ForeignKeys">Whether there are foreign keys.</param>
/// <param name="Checks">Whether there are check constraints.</param>
/// <param name="Indexes">Whether there are indexes.</param>
/// <param name="Strict">Whether there is strict typing.</param>
public sealed record TableDesignerProfile(
    IReadOnlyList<string> Types, bool TableComment, bool ColumnComment, bool Identity, bool ForeignKeys, bool Checks, bool Indexes, bool Strict);

/// <summary>Preview or creation of a designed table. It carries no script: the script is generated again.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Design">The table.</param>
/// <param name="ConfirmationToken">Token of the confirmation, when the user confirmed.</param>
public sealed record CreateTableRequest(Guid SessionId, ISchemaChange Design, string? ConfirmationToken = null);
