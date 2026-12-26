using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Browsing;

/// <summary>A column of a browsed table or view.</summary>
/// <param name="Name">Column name.</param>
/// <param name="DataType">Display type.</param>
/// <param name="IsPrimaryKey">Whether it belongs to the primary key.</param>
/// <param name="Kind">How values of the column are filtered.</param>
public sealed record BrowseColumnDto(string Name, string? DataType, bool IsPrimaryKey, BrowseValueKind Kind);

/// <summary>A filter as the user typed it; the use case converts the text to the column's kind.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Operator">Operator.</param>
/// <param name="Value">Text of the value, absent for the null checks.</param>
public sealed record BrowseFilterDto(string Column, BrowseOperator Operator, string? Value);

/// <summary>Request for one page of a table or view (RF-MDA-030).</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Object ID of the table or view.</param>
/// <param name="Columns">Columns returned by an earlier page, or null on the first one.</param>
/// <param name="Sort">Sort criteria; empty means primary key order.</param>
/// <param name="Filters">Filters, combined with AND.</param>
/// <param name="PageSize">Rows per page.</param>
/// <param name="AfterKey">Key of the last row of the previous page when keyset paging is in use.</param>
/// <param name="Offset">Rows to skip when keyset paging is not in use.</param>
public sealed record BrowseTableRequest(
    Guid SessionId,
    string ObjectId,
    IReadOnlyList<BrowseColumnDto>? Columns,
    IReadOnlyList<BrowseSort> Sort,
    IReadOnlyList<BrowseFilterDto> Filters,
    int PageSize,
    IReadOnlyList<object?>? AfterKey,
    int Offset);

/// <summary>One page of a table or view.</summary>
/// <param name="Columns">All the columns of the object.</param>
/// <param name="Page">The rows, at most the requested page size.</param>
/// <param name="NextKey">Primary key of the last row, to ask for the next page by key.</param>
/// <param name="UsesKeyset">Whether pages follow the primary key (no offset).</param>
/// <param name="IsOrderDeterministic">False when the object has no primary key and no sort: the order of rows is up to the server.</param>
public sealed record DataPageDto(
    IReadOnlyList<BrowseColumnDto> Columns,
    QueryResultPageDto Page,
    IReadOnlyList<object?>? NextKey,
    bool UsesKeyset,
    bool IsOrderDeterministic)
{
    /// <summary>Identity of each row of the page, when the connector gives one (see <c>QueryResultSet.RowIds</c>).</summary>
    public IReadOnlyList<string?>? RowIds { get; init; }
}
