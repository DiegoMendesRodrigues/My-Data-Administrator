namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>Result of breaking the long lines of a SQL text.</summary>
/// <param name="Text">The text with the line breaks inserted (the original when nothing could be done).</param>
/// <param name="BreaksInserted">How many line breaks were inserted.</param>
/// <param name="LongestLine">Length of the longest line of <paramref name="Text"/>.</param>
/// <param name="Complete">False when the text has an unterminated string, quoted name or comment, so nothing was changed.</param>
public sealed record SqlLineBreakResult(string Text, int BreaksInserted, int LongestLine, bool Complete);

/// <summary>
/// Inserts line breaks into very long lines (a minified dump, for example) without changing what the SQL means:
/// only between tokens, never inside a string, quoted name, comment or operator.
/// </summary>
public interface ISqlLineBreaker
{
    /// <summary>Breaks every line longer than <paramref name="maxLineLength"/> at the next safe point after that length.</summary>
    SqlLineBreakResult Break(string dialectId, string sql, int maxLineLength);
}
