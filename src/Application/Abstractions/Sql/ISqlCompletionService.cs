namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>What a suggestion is.</summary>
public enum SqlCompletionKind
{
    /// <summary>A reserved or common word of the dialect.</summary>
    Keyword,

    /// <summary>A schema or catalog.</summary>
    Schema,

    /// <summary>A table.</summary>
    Table,

    /// <summary>A view or materialized view.</summary>
    View,

    /// <summary>A column.</summary>
    Column,
}

/// <summary>An object the explorer has already loaded.</summary>
/// <param name="Name">Object name.</param>
/// <param name="Kind">Kind (never <see cref="SqlCompletionKind.Keyword"/>).</param>
/// <param name="Qualifier">Name of the parent: the schema of a table or view, the table of a column; <c>null</c> at the top.</param>
/// <param name="Detail">Type or key information shown beside the name.</param>
public sealed record SqlKnownObject(string Name, SqlCompletionKind Kind, string? Qualifier, string? Detail = null);

/// <summary>Where the caret is, as far as completion is concerned.</summary>
/// <param name="CanComplete">False inside a string, comment or quoted identifier.</param>
/// <param name="ReplaceStart">Offset of the word being typed.</param>
/// <param name="ReplaceLength">Length of the word being typed (the prefix).</param>
/// <param name="Qualifier">The name before a dot (<c>orders.</c>), without quotes; <c>null</c> when there is none.</param>
/// <param name="ExpectsTable">Whether the previous word asks for a table (<c>FROM</c>, <c>JOIN</c>, <c>INTO</c>, <c>UPDATE</c>).</param>
public sealed record SqlCompletionContext(bool CanComplete, int ReplaceStart, int ReplaceLength, string? Qualifier, bool ExpectsTable);

/// <summary>A suggestion.</summary>
/// <param name="Label">Text shown in the list.</param>
/// <param name="InsertText">Text that replaces the word being typed (quoted when the dialect needs it).</param>
/// <param name="Kind">Kind.</param>
/// <param name="Detail">Extra information, if any.</param>
public sealed record SqlCompletionItem(string Label, string InsertText, SqlCompletionKind Kind, string? Detail);

/// <summary>
/// Initial completion (RF-MDA-021): the dialect's keywords and the objects already loaded, with the columns
/// of <c>table.</c>. A pure function, with no parser, aliases or diagnostics (ADR-MDA-008 is pending).
/// </summary>
public interface ISqlCompletionService
{
    /// <summary>Reads the text around the caret (only a window of a few KiB before it) and says what can be suggested.</summary>
    SqlCompletionContext Analyze(string dialectId, string text, int caret);

    /// <summary>Suggestions for <paramref name="context"/>, best first, at most <paramref name="limit"/>.</summary>
    IReadOnlyList<SqlCompletionItem> Complete(
        string dialectId, string text, SqlCompletionContext context, IReadOnlyCollection<SqlKnownObject> known, int limit = 200);
}
