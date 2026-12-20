using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>The table a change applies to.</summary>
/// <param name="ObjectId">Connector object ID of the table.</param>
/// <param name="Columns">Every column of the table, in order: only these names may appear in a command.</param>
/// <param name="KeyColumns">Columns of the primary key, in order.</param>
public sealed record DataEditTarget(string ObjectId, IReadOnlyList<string> Columns, IReadOnlyList<string> KeyColumns);

/// <summary>A typed value for a column.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Value">Value, or <c>null</c> for SQL NULL.</param>
public sealed record EditValue(string Column, object? Value);

/// <summary>
/// Builds the parameterized <c>UPDATE</c>, <c>INSERT</c> and <c>DELETE</c> of one row (RF-MDA-031, ADR-MDA-018).
/// Pure: no I/O, no value ever goes into the text, and only names listed in the target can appear in it.
/// </summary>
public interface IDataEditProvider
{
    /// <summary>Updates the row whose key columns hold <paramref name="key"/> (same order as the target's key columns).</summary>
    Result<DatabaseCommand> BuildUpdate(DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key);

    /// <summary>Inserts a row with only <paramref name="values"/>; omitted columns take their default.</summary>
    Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values);

    /// <summary>Deletes the row whose key columns hold <paramref name="key"/>.</summary>
    Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key);
}
