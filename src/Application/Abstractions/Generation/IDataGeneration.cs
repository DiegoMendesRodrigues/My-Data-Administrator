using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Schema;

namespace MyDataAdministrator.Application.Abstractions.Generation;

/// <summary>Which generators fit a column, and which one is proposed (RF-MDA-036, ADR-MDA-077). Pure.</summary>
public interface IValueGeneratorCatalog
{
    /// <summary>Generators that fit the column; empty when the application cannot write it.</summary>
    IReadOnlyList<string> GeneratorsFor(string dialect, SchemaColumn column);

    /// <summary>The proposal for the column by its name and type; null when nothing fits.</summary>
    string? Suggest(string dialect, SchemaColumn column);
}

/// <summary>Builds the plan of a batch: included tables, quantities, order, rounds and what is blocked. Pure.</summary>
public interface IGenerationPlanner
{
    /// <summary>Plans the batch.</summary>
    /// <param name="schema">Structure of the database.</param>
    /// <param name="choices">What the user asked.</param>
    /// <param name="rowCounts">
    /// Rows of each table that may matter, by <c>schema.name</c>; -1 when it cannot be read. A table that is not here cannot
    /// receive rows.
    /// </param>
    GenerationPlan Plan(SchemaSnapshot schema, IReadOnlyList<GenerationTableChoice> choices, IReadOnlyDictionary<string, long> rowCounts);
}

/// <summary>A column a row generator fills.</summary>
/// <param name="Column">Column.</param>
/// <param name="Generator">Generator ID; null when a reference fills it.</param>
/// <param name="NullPercent">Share of NULL.</param>
/// <param name="Argument">Values of the list.</param>
/// <param name="Unique">Whether no two rows may have the same value: the value carries the row number.</param>
/// <param name="FirstNumber">First number of a sequence, and offset of unique values.</param>
public sealed record GeneratedColumn(
    SchemaColumn Column, string? Generator, int NullPercent, string? Argument, bool Unique, long FirstNumber);

/// <summary>A foreign key a row generator fills from the keys of the referenced table.</summary>
/// <param name="Columns">Positions, in the list of columns, of the columns of the key.</param>
/// <param name="Placeholder">What to show when the keys do not exist yet.</param>
public sealed record GeneratedReference(IReadOnlyList<int> Columns, string Placeholder);

/// <summary>What a row generator writes.</summary>
/// <param name="Dialect">Dialect, which decides the types of the values.</param>
/// <param name="Table">Table key, part of the seed.</param>
/// <param name="Seed">Seed of the run.</param>
/// <param name="Columns">Columns written, in order.</param>
/// <param name="References">Foreign keys.</param>
/// <param name="Combination">References whose keys, together, may not repeat (one-to-one and link tables).</param>
/// <param name="UsedCombinations">Combinations already in the table, as <see cref="IRowGenerator.CombinationOf"/> writes them.</param>
public sealed record RowRecipe(
    string Dialect,
    string Table,
    int Seed,
    IReadOnlyList<GeneratedColumn> Columns,
    IReadOnlyList<GeneratedReference> References,
    IReadOnlyList<int> Combination,
    IReadOnlySet<string> UsedCombinations);

/// <summary>Writes the rows of one table, one after the other, keeping no row in memory.</summary>
public interface IRowGenerator
{
    /// <summary>
    /// Keys of a reference: each is one value per column of the key. An empty list writes NULL; null writes the placeholder.
    /// </summary>
    void SetKeys(int reference, IReadOnlyList<IReadOnlyList<object?>>? keys);

    /// <summary>Forces a reference to NULL, for a first round.</summary>
    void SetEmpty(int reference, bool empty);

    /// <summary>
    /// The first row refers to itself: the columns of the reference take the values of these columns. The following rows
    /// draw from the keys of the rows already written.
    /// </summary>
    void SelfReference(int reference, IReadOnlyList<int> referencedColumns);

    /// <summary>The next row, or null when no other combination of keys is left.</summary>
    object?[]? Next();

    /// <summary>The text of a combination of keys, to tell a used one.</summary>
    string CombinationOf(IReadOnlyList<object?> values);
}

/// <summary>Creates row generators.</summary>
public interface IRowGeneratorFactory
{
    /// <summary>A generator for the recipe.</summary>
    IRowGenerator Create(RowRecipe recipe);
}
