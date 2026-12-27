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
    /// <remarks>
    /// <paramref name="expected"/> are values the row must still have (ADR-MDA-094): when another writer changed one, no
    /// row is affected.
    /// </remarks>
    Result<DatabaseCommand> BuildUpdate(
        DataEditTarget target, IReadOnlyList<EditValue> values, IReadOnlyList<object?> key, IReadOnlyList<EditValue>? expected = null);

    /// <summary>
    /// Whether the server accepts <c>=</c> between a column of this type and the value read from it, so it can be one of the
    /// expected values of <see cref="BuildUpdate"/>.
    /// </summary>
    bool CanCompare(string dataType) => true;

    /// <summary>Inserts a row with only <paramref name="values"/>; omitted columns take their default.</summary>
    Result<DatabaseCommand> BuildInsert(DataEditTarget target, IReadOnlyList<EditValue> values);

    /// <summary>
    /// Most rows one multi-row <c>INSERT</c> may carry for a table with <paramref name="columnCount"/> columns, within the
    /// parameter and row limits of the server (ADR-MDA-022). At least 1.
    /// </summary>
    int MaxRowsPerInsert(int columnCount);

    /// <summary>
    /// One <c>INSERT ... VALUES (...), (...)</c> with <paramref name="rows"/> (each with a value per column of
    /// <paramref name="columns"/>, in that order). Fails when the rows exceed <see cref="MaxRowsPerInsert"/>.
    /// </summary>
    Result<DatabaseCommand> BuildInsertBatch(DataEditTarget target, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows);

    /// <summary>Deletes the row whose key columns hold <paramref name="key"/>.</summary>
    Result<DatabaseCommand> BuildDelete(DataEditTarget target, IReadOnlyList<object?> key);

    /// <summary>
    /// What a bulk copy with explicit identity values needs around it: a command before the inserts and one after them; both
    /// null where the database needs nothing.
    /// </summary>
    (DatabaseCommand? Before, DatabaseCommand? After) BuildIdentityCommands(DataEditTarget target, string column) => (null, null);
}
