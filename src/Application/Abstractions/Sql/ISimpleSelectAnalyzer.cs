namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>The one table a simple <c>SELECT</c> reads.</summary>
/// <param name="Schema">Schema (or database) written before the table; null when only the table was written.</param>
/// <param name="Table">Table name as written (case as typed, unquoted names only).</param>
public sealed record SimpleSelectSource(string? Schema, string Table);

/// <summary>
/// Recognizes a plain <c>SELECT columns FROM table [WHERE ...] [ORDER BY ...] [LIMIT ...]</c>, the only kind of result
/// that can lead back to a table to edit (ADR-MDA-021). There is no parser: any join, subquery, function, grouping,
/// union or quoted name makes the answer "none".
/// </summary>
public interface ISimpleSelectAnalyzer
{
    /// <summary>Returns the source table when <paramref name="sql"/> is one simple single-table select; otherwise null.</summary>
    SimpleSelectSource? Analyze(string connectorId, string sql);
}
