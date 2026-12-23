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
public sealed record CreateTableRequest(Guid SessionId, DesignTableChange Design, string? ConfirmationToken = null);
