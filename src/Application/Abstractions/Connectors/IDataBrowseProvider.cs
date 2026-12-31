using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Connectors;

/// <summary>
/// Builds the paged, sorted and filtered read of one table or view (RF-MDA-030, EAS §10.2). The SQL is the
/// connector's: quoting, paging syntax and parameter style depend on the dialect and the driver. Pure: no I/O.
/// </summary>
public interface IDataBrowseProvider
{
    /// <summary>Builds the command for one page. It never contains user text: values travel as parameters.</summary>
    Result<DatabaseCommand> BuildPageCommand(DataPageQuery query);

    /// <summary>
    /// Builds the read of every row that matches the filters, in the order of the sort (or the primary key), with no
    /// paging: the page size, key and offset of <paramref name="query"/> are ignored. Used by exports.
    /// </summary>
    Result<DatabaseCommand> BuildReadAllCommand(DataPageQuery query);

    /// <summary>
    /// Builds the read of the rows of one table that contain a text in one of the columns (ADR-MDA-074): the term travels as a
    /// parameter, with the wildcards of the dialect escaped. The result has the columns asked for and, when the server can say
    /// it, one column <c>mda_m&lt;i&gt;</c> (1 or 0) for each searched column, in the order of
    /// <see cref="DataSearchQuery.SearchColumns"/>.
    /// </summary>
    Result<DatabaseCommand> BuildSearchCommand(DataSearchQuery query) =>
        Error.Unsupported("search.unsupported", "This connector cannot search the data of tables.");

    /// <summary>Most keys one <see cref="BuildRowsByKeyCommand"/> may carry for a key of <paramref name="keyColumns"/> columns.</summary>
    int MaxKeysPerRead(int keyColumns) => 200;

    /// <summary>Builds the read of the rows of a table that have one of the keys, in no particular order (ADR-MDA-076).</summary>
    Result<DatabaseCommand> BuildRowsByKeyCommand(DataKeyQuery query) =>
        Error.Unsupported("compare.unsupported", "This connector cannot read rows by their keys.");

    /// <summary>Whether this connector can calculate over a whole table (<see cref="BuildAggregateCommand"/>) or query.</summary>
    bool SupportsAggregation => false;

    /// <summary>Builds the <c>GROUP BY</c> of a whole table or view with the filters (ADR-MDA-075).</summary>
    Result<DatabaseCommand> BuildAggregateCommand(DataAggregateQuery query) =>
        Error.Unsupported("aggregate.unsupported", "This connector cannot calculate over a whole table.");
}

/// <summary>Rows of one table by their keys.</summary>
/// <param name="ObjectId">Connector object ID of the table.</param>
/// <param name="Columns">Columns to read.</param>
/// <param name="KeyColumns">Columns of the key, in the order of the values of each key.</param>
/// <param name="Keys">The keys; a key column is never NULL.</param>
public sealed record DataKeyQuery(
    string ObjectId,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> KeyColumns,
    IReadOnlyList<IReadOnlyList<object?>> Keys);

/// <summary>A search in one table.</summary>
/// <param name="ObjectId">Connector object ID of the table.</param>
/// <param name="Columns">All the columns of the table.</param>
/// <param name="KeyColumns">Columns that identify the row, returned with it.</param>
/// <param name="SearchColumns">Columns searched; the term may be in any of them.</param>
/// <param name="Term">Text to look for.</param>
/// <param name="Limit">Most rows to return.</param>
public sealed record DataSearchQuery(
    string ObjectId,
    IReadOnlyList<BrowseColumn> Columns,
    IReadOnlyList<string> KeyColumns,
    IReadOnlyList<string> SearchColumns,
    string Term,
    int Limit);

/// <summary>
/// A grouped calculation of one table or view. The result has, in order: the grouping columns; the number of rows of the
/// group; then each calculation — one column for count, nulls (the count of the values, from which the nulls are worked out),
/// distinct, sum, minimum and maximum, and two for the average (the sum and the count). At most <paramref name="MaxGroups"/>
/// plus one groups are read, so that the cut can be told.
/// </summary>
/// <param name="ObjectId">Connector object ID of the table or view.</param>
/// <param name="Columns">All the columns of the object.</param>
/// <param name="Filters">Filters, already converted.</param>
/// <param name="Spec">What to calculate.</param>
/// <param name="MaxGroups">Most groups to show.</param>
public sealed record DataAggregateQuery(
    string ObjectId,
    IReadOnlyList<BrowseColumn> Columns,
    IReadOnlyList<BrowseFilter> Filters,
    AggregateSpec Spec,
    int MaxGroups);

/// <summary>Kind of value a column holds, as far as filtering is concerned.</summary>
public enum BrowseValueKind
{
    /// <summary>Character data.</summary>
    Text,

    /// <summary>Whole numbers.</summary>
    Integer,

    /// <summary>Fractional numbers.</summary>
    Decimal,

    /// <summary>True or false.</summary>
    Boolean,

    /// <summary>Date, time or both.</summary>
    DateTime,

    /// <summary>Bytes: only null checks.</summary>
    Binary,

    /// <summary>Anything else: compared as text.</summary>
    Other,
}

/// <summary>A column of the object being browsed.</summary>
/// <param name="Name">Column name.</param>
/// <param name="IsPrimaryKey">Whether it belongs to the primary key.</param>
/// <param name="Kind">Value kind.</param>
public sealed record BrowseColumn(string Name, bool IsPrimaryKey, BrowseValueKind Kind);

/// <summary>One sort criterion.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Descending">Whether the order is descending.</param>
public sealed record BrowseSort(string Column, bool Descending);

/// <summary>Filter operators; filters are always combined with AND.</summary>
public enum BrowseOperator
{
    /// <summary>Equal.</summary>
    Equals,

    /// <summary>Not equal.</summary>
    NotEquals,

    /// <summary>Less than.</summary>
    Less,

    /// <summary>Less than or equal.</summary>
    LessOrEqual,

    /// <summary>Greater than.</summary>
    Greater,

    /// <summary>Greater than or equal.</summary>
    GreaterOrEqual,

    /// <summary>Contains the text.</summary>
    Contains,

    /// <summary>Starts with the text.</summary>
    StartsWith,

    /// <summary>Is null.</summary>
    IsNull,

    /// <summary>Is not null.</summary>
    IsNotNull,
}

/// <summary>One filter. <paramref name="Value"/> is already converted to the column's kind (or text for Contains and StartsWith).</summary>
/// <param name="Column">Column name.</param>
/// <param name="Operator">Operator.</param>
/// <param name="Value">Typed value, absent for the null checks.</param>
public sealed record BrowseFilter(string Column, BrowseOperator Operator, object? Value);

/// <summary>A page of an object.</summary>
/// <param name="ObjectId">Connector object ID of a table, view or materialized view.</param>
/// <param name="Columns">All the columns, in order.</param>
/// <param name="Sort">Sort criteria; empty means primary key order when there is one.</param>
/// <param name="Filters">Filters.</param>
/// <param name="PageSize">Rows wanted; the command reads one more to tell whether there is another page.</param>
/// <param name="AfterKey">Primary key values of the last row of the previous page (keyset paging), or null.</param>
/// <param name="Offset">Rows to skip when keyset paging does not apply.</param>
public sealed record DataPageQuery(
    string ObjectId,
    IReadOnlyList<BrowseColumn> Columns,
    IReadOnlyList<BrowseSort> Sort,
    IReadOnlyList<BrowseFilter> Filters,
    int PageSize,
    IReadOnlyList<object?>? AfterKey,
    int Offset)
{
    /// <summary>Whether a filter or a sort names a column that is not in <see cref="Columns"/>.</summary>
    public bool NamesUnknownColumn()
    {
        var known = Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        return Filters.Any(f => !known.Contains(f.Column)) || Sort.Any(s => !known.Contains(s.Column));
    }
}
