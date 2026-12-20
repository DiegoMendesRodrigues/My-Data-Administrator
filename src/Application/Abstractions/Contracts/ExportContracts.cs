using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Browsing;

namespace MyDataAdministrator.Application.Contracts.Export;

/// <summary>File formats of an export (ADR-MDA-019).</summary>
public enum ExportFormat
{
    /// <summary>Comma separated values (RFC 4180).</summary>
    Csv,

    /// <summary>Tab separated values.</summary>
    Tsv,

    /// <summary>One JSON array of objects.</summary>
    Json,

    /// <summary>One JSON object per line.</summary>
    JsonLines,

    /// <summary>SQL <c>INSERT</c> statements, one per row.</summary>
    Insert,

    /// <summary>Excel workbook with one worksheet (at most 1,048,576 rows, the header included).</summary>
    Xlsx,
}

/// <summary>Options of the writers.</summary>
/// <param name="Header">Whether CSV and TSV start with the column names.</param>
/// <param name="Bom">Whether CSV and TSV start with a UTF-8 byte order mark (Excel needs it).</param>
/// <param name="ProtectFormulas">Whether text that a spreadsheet would run as a formula is prefixed with an apostrophe.</param>
/// <param name="InsertTarget">Already quoted name of the table in INSERT statements.</param>
public sealed record ExportOptions(bool Header = true, bool Bom = true, bool ProtectFormulas = true, string? InsertTarget = null);

/// <summary>A conversion the export had to make, aggregated by column and kind. It never carries values.</summary>
/// <param name="Column">Column name.</param>
/// <param name="Kind">What happened, for example <c>formula_protected</c> or <c>unsupported_type</c>.</param>
/// <param name="Count">How many values.</param>
/// <param name="FirstRow">Number of the first row (from 1) where it happened.</param>
public sealed record ExportWarningDto(string Column, string Kind, long Count, long FirstRow);

/// <summary>Request to export a table, a view or the result of a query to a file (RF-MDA-031).</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Table or view to export, or null when exporting a query.</param>
/// <param name="Columns">Columns of the object, if known.</param>
/// <param name="Sort">Sort criteria of the object.</param>
/// <param name="Filters">Filters of the object.</param>
/// <param name="Sql">Text of a single read statement, when exporting a query result.</param>
/// <param name="Format">File format.</param>
/// <param name="Options">Writer options.</param>
/// <param name="FilePath">Absolute path of the file to write.</param>
/// <param name="Overwrite">Whether an existing file may be replaced (the save dialog already asked).</param>
/// <param name="MaxRows">Row limit, or null for none.</param>
public sealed record ExportRequest(
    Guid SessionId,
    string? ObjectId,
    IReadOnlyList<BrowseColumnDto>? Columns,
    IReadOnlyList<BrowseSort> Sort,
    IReadOnlyList<BrowseFilterDto> Filters,
    string? Sql,
    ExportFormat Format,
    ExportOptions Options,
    string FilePath,
    bool Overwrite,
    long? MaxRows = null);

/// <summary>What an export did.</summary>
/// <param name="RowsWritten">Rows in the file.</param>
/// <param name="Truncated">Whether the row limit stopped the export.</param>
/// <param name="Bytes">Size of the file.</param>
/// <param name="DurationMilliseconds">Time spent.</param>
/// <param name="Warnings">Conversions made, aggregated.</param>
public sealed record ExportReportDto(
    long RowsWritten,
    bool Truncated,
    long Bytes,
    long DurationMilliseconds,
    IReadOnlyList<ExportWarningDto> Warnings);
