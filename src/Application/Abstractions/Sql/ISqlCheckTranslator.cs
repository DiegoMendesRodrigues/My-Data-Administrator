namespace MyDataAdministrator.Application.Abstractions.Sql;

/// <summary>Rewrites a simple CHECK expression of one dialect in another one (ADR-MDA-073).</summary>
public interface ISqlCheckTranslator
{
    /// <summary>
    /// The expression in the target dialect, built token by token; null when it has anything but the columns, comparisons,
    /// IN, BETWEEN, IS NULL, AND, OR, NOT and literals.
    /// </summary>
    string? Translate(string sourceDialect, string targetDialect, string expression, IReadOnlyList<string> columns);
}
