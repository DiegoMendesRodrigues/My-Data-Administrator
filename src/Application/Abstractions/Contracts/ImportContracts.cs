using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Contracts.Queries;

namespace MyDataAdministrator.Application.Contracts.Import;

/// <summary>What to do with a row that cannot be converted.</summary>
public enum ImportErrorPolicy
{
    /// <summary>The import stops with an error.</summary>
    Stop,

    /// <summary>The row is skipped and counted; errors from the database still stop everything.</summary>
    Skip,

    /// <summary>Every row that can go in does: rows refused by the conversion or by the database are listed, not fatal.</summary>
    Partial,
}

/// <summary>Maps one column of the file to one column of the table.</summary>
/// <param name="SourceIndex">Index of the column in the file.</param>
/// <param name="TargetColumn">Name of the column in the table.</param>
public sealed record ImportColumnMapping(int SourceIndex, string TargetColumn);

/// <summary>Request for the first rows of a file and the suggested mapping.</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Destination table.</param>
/// <param name="FilePath">Full path of the file.</param>
/// <param name="Options">How to read it.</param>
/// <param name="MaxRows">Rows to return, 1 to 100.</param>
public sealed record ImportPreviewRequest(Guid SessionId, string ObjectId, string FilePath, ImportFileOptions Options, int MaxRows = 50);

/// <summary>A column of the destination table.</summary>
/// <param name="Name">Column name.</param>
/// <param name="DataType">Declared type.</param>
/// <param name="IsPrimaryKey">Whether it is part of the primary key.</param>
/// <param name="Mappable">Whether the import can fill it (binary and unknown types cannot).</param>
public sealed record ImportTargetColumnDto(string Name, string? DataType, bool IsPrimaryKey, bool Mappable);

/// <summary>The first rows of a file.</summary>
/// <param name="SourceColumns">Column names of the file.</param>
/// <param name="Rows">First rows, as text.</param>
/// <param name="TargetColumns">Columns of the table.</param>
/// <param name="SuggestedMapping">Mapping by equal name, ignoring case.</param>
/// <param name="Sheets">Sheets of an XLSX; empty otherwise.</param>
public sealed record ImportPreviewDto(
    IReadOnlyList<string> SourceColumns,
    IReadOnlyList<IReadOnlyList<string?>> Rows,
    IReadOnlyList<ImportTargetColumnDto> TargetColumns,
    IReadOnlyList<ImportColumnMapping> SuggestedMapping,
    IReadOnlyList<string> Sheets);

/// <summary>Request to import a file (RF-MDA-032, RN-MDA-009).</summary>
/// <param name="SessionId">Open session.</param>
/// <param name="ObjectId">Destination table.</param>
/// <param name="FilePath">Full path of the file.</param>
/// <param name="Options">How to read it.</param>
/// <param name="Mapping">Which file column fills which table column; the others take their default.</param>
/// <param name="Policy">What to do with a row that cannot be converted.</param>
/// <param name="BatchSize">Rows between two progress reports and cancellation checks (RF-MDA-035), 1 to 10,000.</param>
/// <param name="MaxRows">Most rows to read, or <c>null</c> for the default limit.</param>
/// <param name="MaxErrors">Most conversion errors tolerated with <see cref="ImportErrorPolicy.Skip"/>.</param>
/// <param name="ConfirmationToken">Token of the confirmation the user gave for this exact import.</param>
public sealed record ImportRequest(
    Guid SessionId,
    string ObjectId,
    string FilePath,
    ImportFileOptions Options,
    IReadOnlyList<ImportColumnMapping> Mapping,
    ImportErrorPolicy Policy = ImportErrorPolicy.Stop,
    int BatchSize = 500,
    long? MaxRows = null,
    int MaxErrors = 1000,
    string? ConfirmationToken = null);

/// <summary>Conversion errors of one column, without values.</summary>
/// <param name="Column">Table column.</param>
/// <param name="Code">Error code.</param>
/// <param name="Count">How many rows.</param>
/// <param name="FirstLines">First lines of the file where it happened (up to 10).</param>
public sealed record ImportErrorDto(string Column, string Code, long Count, IReadOnlyList<long> FirstLines);

/// <summary>Impact summary shown before applying (RN-MDA-009).</summary>
/// <param name="Target">Destination table.</param>
/// <param name="Production">Whether the connection is production.</param>
/// <param name="RowsRead">Rows read.</param>
/// <param name="RowsValid">Rows that can be inserted.</param>
/// <param name="RowsInvalid">Rows that cannot be converted.</param>
/// <param name="Truncated">Whether reading stopped at the row limit.</param>
/// <param name="Transactional">Whether everything runs in one transaction that is undone on failure.</param>
/// <param name="DefaultColumns">Table columns that take their default.</param>
/// <param name="Errors">Conversion errors by column and code.</param>
public sealed record ImportAnalysisDto(
    string Target,
    bool Production,
    long RowsRead,
    long RowsValid,
    long RowsInvalid,
    bool Truncated,
    bool Transactional,
    IReadOnlyList<string> DefaultColumns,
    IReadOnlyList<ImportErrorDto> Errors);

/// <summary>Outcome of an import; never carries values.</summary>
/// <param name="Applied">Whether the rows were inserted.</param>
/// <param name="RowsRead">Rows read.</param>
/// <param name="RowsInserted">Rows now in the table because of this import.</param>
/// <param name="RowsSkipped">Rows skipped by the policy.</param>
/// <param name="Transactional">Whether it ran in a transaction.</param>
/// <param name="ErrorCode">Error code, when not applied.</param>
/// <param name="Message">Error message, when not applied.</param>
/// <param name="FailedLine">Line of the file that made the database fail, when known.</param>
/// <param name="DurationMs">Time spent.</param>
/// <param name="Analysis">The impact summary.</param>
/// <param name="Confirmation">Set when nothing ran because the user must confirm first.</param>
/// <param name="Failures">Rows that did not go in (partial mode).</param>
/// <param name="InsertedLines">Lines of the file that went in (partial mode).</param>
/// <param name="FileHash">SHA-256 of the file that was read.</param>
public sealed record ImportReportDto(
    bool Applied,
    long RowsRead,
    long RowsInserted,
    long RowsSkipped,
    bool Transactional,
    string? ErrorCode,
    string? Message,
    long? FailedLine,
    long DurationMs,
    ImportAnalysisDto? Analysis,
    ConfirmationRequestDto? Confirmation,
    IReadOnlyList<ImportRowFailureDto>? Failures = null,
    IReadOnlyList<long>? InsertedLines = null,
    string? FileHash = null);

/// <summary>A row of the file that did not go in.</summary>
/// <param name="Line">Line of the file.</param>
/// <param name="Column">Column, when known.</param>
/// <param name="Reason">Error code or message of the database; shown and saved by the user, never logged.</param>
public sealed record ImportRowFailureDto(long Line, string Column, string Reason);

/// <summary>Format of the import report.</summary>
public enum ImportReportFormat
{
    /// <summary>Readable text, with the totals.</summary>
    Txt,

    /// <summary>Comma separated values.</summary>
    Csv,

    /// <summary>Excel workbook.</summary>
    Xlsx,
}

/// <summary>Texts of the report, in the language of the interface.</summary>
public sealed record ImportReportLabels(
    IReadOnlyList<string> Summary, string Line, string Status, string Reason, string Inserted, string NotInserted, string NotProcessed);

/// <summary>Writes the report of an import: every row of the file, with what happened to it.</summary>
public sealed record ImportReportExportRequest(
    Guid SessionId, ImportRequest Source, ImportReportDto Report, ImportReportFormat Format, string OutputPath, ImportReportLabels Labels);
