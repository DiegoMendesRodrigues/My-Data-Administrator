namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>One statement (or, in T-SQL, one batch) found in a text.</summary>
/// <param name="Start">Offset of the text that goes to the driver.</param>
/// <param name="Length">Length of that text, without the terminator, the <c>GO</c> line or the <c>DELIMITER</c> line.</param>
/// <param name="ExtentEnd">
/// Offset where the next statement starts (or the text length): the caret belongs to this statement from
/// <see cref="Start"/> up to here, so a caret right after the <c>;</c>, or in the white space and comments
/// that follow, still picks this statement.
/// </param>
public readonly record struct SqlStatementSpan(int Start, int Length, int ExtentEnd)
{
    /// <summary>Offset just after the statement text.</summary>
    public int End => Start + Length;
}

/// <summary>The statements of a text.</summary>
/// <param name="Statements">The statements in order; empty ones (only white space or comments) are not listed.</param>
/// <param name="IsComplete">False when a comment, literal or quoted identifier is not terminated; the last statement then runs to the end of the text.</param>
/// <param name="HasBatchRepeat">True when a T-SQL <c>GO n</c> asks to repeat a batch (<c>n</c> above 1), which is not supported.</param>
public sealed record SqlSplitResult(IReadOnlyList<SqlStatementSpan> Statements, bool IsComplete, bool HasBatchRepeat = false);

/// <summary>
/// Splits a SQL text into statements by lexical rules of the dialect (no parser, ADR-MDA-008): strings,
/// comments, quoted identifiers, dollar quoting, <c>GO</c>, <c>DELIMITER</c> and trigger bodies.
/// </summary>
public interface IStatementSplitter
{
    /// <summary>Splits <paramref name="sql"/> with the rules of the dialect (<c>ansi</c> when unknown).</summary>
    SqlSplitResult Split(string dialectId, string sql);
}

/// <summary>Decides whether a command may carry credentials, so the history keeps no text for it (ADR-MDA-006).</summary>
public interface ISqlCredentialDetector
{
    /// <summary>Whether the command may carry credentials. Conservative: when in doubt the answer is yes.</summary>
    bool MayContainCredentials(string sql);
}
