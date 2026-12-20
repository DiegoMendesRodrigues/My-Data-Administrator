using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.Abstractions.Import;

/// <summary>File formats the import reads (RF-MDA-032, ADR-MDA-019).</summary>
public enum ImportFormat
{
    /// <summary>Comma separated values.</summary>
    Csv,

    /// <summary>Tab separated values.</summary>
    Tsv,

    /// <summary>One JSON array of flat objects.</summary>
    Json,

    /// <summary>One flat JSON object per line.</summary>
    JsonLines,

    /// <summary>Excel workbook (.xlsx), one sheet.</summary>
    Xlsx,
}

/// <summary>Text encoding of a CSV, TSV or JSON Lines file.</summary>
public enum ImportEncoding
{
    /// <summary>UTF-8, strict (a BOM for UTF-16 is detected).</summary>
    Utf8,

    /// <summary>Latin-1 (ISO 8859-1).</summary>
    Latin1,
}

/// <summary>How to read a file.</summary>
/// <param name="Format">Format.</param>
/// <param name="HasHeader">Whether the first row (CSV, TSV, XLSX) names the columns.</param>
/// <param name="Delimiter">Separator of CSV; <c>null</c> for the format default.</param>
/// <param name="Encoding">Encoding of the text formats.</param>
/// <param name="Sheet">Sheet name of an XLSX; <c>null</c> is the first one.</param>
/// <param name="EmptyTextIsNull">Whether an empty field in a text column is NULL (otherwise it is an empty text).</param>
public sealed record ImportFileOptions(
    ImportFormat Format,
    bool HasHeader = true,
    char? Delimiter = null,
    ImportEncoding Encoding = ImportEncoding.Utf8,
    string? Sheet = null,
    bool EmptyTextIsNull = false);

/// <summary>What a read produced.</summary>
public enum ImportReadStatus
{
    /// <summary>A row is available in <see cref="IImportReader.Current"/>.</summary>
    Row,

    /// <summary>The row is malformed; reading can go on with the next one.</summary>
    RowError,

    /// <summary>No more rows.</summary>
    End,
}

/// <summary>Result of one read.</summary>
/// <param name="Status">What happened.</param>
/// <param name="ErrorCode">Code of the row error, when it is one.</param>
public readonly record struct ImportReadResult(ImportReadStatus Status, string? ErrorCode = null);

/// <summary>Reads the rows of a file one at a time, in the invariant culture (RNF-MDA-007).</summary>
public interface IImportReader : IAsyncDisposable
{
    /// <summary>Column names: the header, or "Column N" without one.</summary>
    IReadOnlyList<string> Columns { get; }

    /// <summary>The current row; the list is reused by the next read. A <c>null</c> is a missing or NULL value.</summary>
    IReadOnlyList<string?> Current { get; }

    /// <summary>Line (or row) number of the last read, from 1, counting the header.</summary>
    long LineNumber { get; }

    /// <summary>Reads the next row. A failure is fatal for the file (encoding, structure, limit).</summary>
    ValueTask<Result<ImportReadResult>> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>Opens the reader of a format.</summary>
public interface IImportReaderFactory
{
    /// <summary>Opens a reader over <paramref name="input"/>, a seekable stream, and checks the file limits.</summary>
    Task<Result<IImportReader>> OpenAsync(Stream input, ImportFileOptions options, CancellationToken cancellationToken);

    /// <summary>Lists the sheets of an XLSX.</summary>
    Result<IReadOnlyList<string>> ListSheets(Stream input);
}
