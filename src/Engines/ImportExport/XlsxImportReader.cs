using System.Globalization;
using System.IO.Compression;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.BuildingBlocks;
using Sylvan.Data.Excel;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// XLSX reader over Sylvan.Data.Excel (ADR-MDA-019). The package is inspected first (zip bomb limits), only the XLSX
/// format is opened, formulas count by their cached value and nothing is evaluated.
/// </summary>
internal sealed class XlsxImportReader : IImportReader
{
    private readonly ExcelDataReader _reader;
    private readonly List<string?> _current = [];
    private string[] _columns = [];
    private ImportReadResult? _first;
    private long _line;

    private XlsxImportReader(ExcelDataReader reader) => _reader = reader;

    public IReadOnlyList<string> Columns => _columns;

    public IReadOnlyList<string?> Current => _current;

    public long LineNumber => _line;

    /// <summary>Checks the package against the limits; the stream is left at the start.</summary>
    public static Error? Inspect(Stream input)
    {
        if (!input.CanSeek)
        {
            return Error.Validation("import.file_invalid", "The file cannot be read.");
        }

        input.Position = 0;
        try
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > ImportLimits.MaxZipEntries)
            {
                return Error.Validation("import.zip_limits", "The workbook has too many parts.");
            }

            long total = 0;
            foreach (var entry in zip.Entries)
            {
                total += entry.Length;
                var ratio = entry.CompressedLength == 0 ? (entry.Length == 0 ? 0 : long.MaxValue) : entry.Length / entry.CompressedLength;
                if (total > ImportLimits.MaxZipUncompressedBytes || ratio > ImportLimits.MaxZipRatio && entry.Length > 1024 * 1024)
                {
                    return Error.Validation("import.zip_limits", "The workbook is larger than the limits allow when uncompressed.");
                }

                if (entry.FullName.EndsWith("sharedStrings.xml", StringComparison.OrdinalIgnoreCase) && entry.Length > ImportLimits.MaxSharedStringsBytes)
                {
                    return Error.Validation("import.zip_limits", "The workbook's text table is too large.");
                }
            }

            if (!zip.Entries.Any(e => e.FullName.Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("import.file_invalid", "The file is not an .xlsx workbook.");
            }
        }
        catch (InvalidDataException)
        {
            return Error.Validation("import.file_invalid", "The file is not an .xlsx workbook.");
        }
        finally
        {
            input.Position = 0;
        }

        return null;
    }

    public static Result<IReadOnlyList<string>> ListSheets(Stream input)
    {
        if (Inspect(input) is { } error)
        {
            return error;
        }

        try
        {
            using var reader = ExcelDataReader.Create(input, ExcelWorkbookType.ExcelXml, new ExcelDataReaderOptions { Schema = ExcelSchema.NoHeaders });
            var names = new List<string>();
            do
            {
                names.Add(reader.WorksheetName ?? string.Empty);
            }
            while (reader.NextResult());
            return names;
        }
        catch (Exception ex) when (IsBrokenFile(ex))
        {
            return Error.Validation("import.file_invalid", "The file is not an .xlsx workbook.");
        }
        finally
        {
            input.Position = 0;
        }
    }

    public static Result<IImportReader> Open(Stream input, ImportFileOptions options)
    {
        if (Inspect(input) is { } error)
        {
            return error;
        }

        ExcelDataReader reader;
        try
        {
            reader = ExcelDataReader.Create(input, ExcelWorkbookType.ExcelXml, new ExcelDataReaderOptions { Schema = ExcelSchema.NoHeaders });
        }
        catch (Exception ex) when (IsBrokenFile(ex))
        {
            return InvalidFile;
        }

        try
        {
            return Start(reader, options);
        }
        catch (Exception ex) when (IsBrokenFile(ex))
        {
            reader.Dispose();
            return InvalidFile;
        }
    }

    private static Result<IImportReader> Start(ExcelDataReader reader, ImportFileOptions options)
    {
        if (options.Sheet is not null)
        {
            var found = false;
            do
            {
                if (string.Equals(reader.WorksheetName, options.Sheet, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }
            while (reader.NextResult());
            if (!found)
            {
                reader.Dispose();
                return Error.Validation("import.sheet_not_found", "The workbook has no sheet with that name.");
            }
        }

        var result = new XlsxImportReader(reader);
        if (!reader.Read())
        {
            reader.Dispose();
            return Error.Validation("import.file_empty", "The sheet has no rows.");
        }

        result._line = 1;
        var width = reader.RowFieldCount;
        if (width is 0 or > ImportLimits.MaxColumns)
        {
            reader.Dispose();
            return Error.Validation("import.too_many_columns", "The sheet has no columns or too many.");
        }

        if (options.HasHeader)
        {
            result._columns = [.. Enumerable.Range(0, width).Select(i => reader.IsDBNull(i) || IsErrorCell(reader, i) || string.IsNullOrWhiteSpace(Text(reader, i)) ? "Column " + (i + 1) : Text(reader, i)!.Trim())];
        }
        else
        {
            result._columns = [.. Enumerable.Range(1, width).Select(i => "Column " + i)];
            result._first = result.CheckRow();
        }

        return result;
    }

    public ValueTask<Result<ImportReadResult>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_first is { } first)
        {
            _first = null;
            return ValueTask.FromResult(Result<ImportReadResult>.Success(first));
        }

        try
        {
            return ValueTask.FromResult(Result<ImportReadResult>.Success(ReadRow()));
        }
        catch (Exception ex) when (IsBrokenFile(ex))
        {
            return ValueTask.FromResult(Result<ImportReadResult>.Failure(InvalidFile));
        }
    }

    private ImportReadResult ReadRow()
    {
        if (!_reader.Read())
        {
            return new ImportReadResult(ImportReadStatus.End);
        }

        _line++;
        return CheckRow();
    }

    private ImportReadResult CheckRow()
    {
        if (_reader.RowFieldCount > _columns.Length)
        {
            return new ImportReadResult(ImportReadStatus.RowError, "import.field_count");
        }

        for (var i = 0; i < _reader.RowFieldCount; i++)
        {
            if (IsErrorCell(_reader, i))
            {
                return new ImportReadResult(ImportReadStatus.RowError, "import.cell_error");
            }
        }

        Fill();
        return new ImportReadResult(ImportReadStatus.Row);
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        return ValueTask.CompletedTask;
    }

    private static Error InvalidFile => Error.Validation("import.file_invalid", "The workbook is damaged and cannot be read.");

    /// <summary>What the package throws for a damaged workbook; the parts are read as they are needed, so it can be at any row.</summary>
    private static bool IsBrokenFile(Exception ex) =>
        ex is System.Xml.XmlException or InvalidDataException or InvalidOperationException or NotSupportedException or FormatException or OverflowException or IndexOutOfRangeException;

    private void Fill()
    {
        _current.Clear();
        for (var i = 0; i < _columns.Length; i++)
        {
            _current.Add(i < _reader.RowFieldCount ? Text(_reader, i) : null);
        }
    }

    private static bool IsErrorCell(ExcelDataReader reader, int i) =>
        !reader.IsDBNull(i) && reader.GetExcelDataType(i) == ExcelDataType.Error;

    private static string? Text(ExcelDataReader reader, int i)
    {
        if (reader.IsDBNull(i))
        {
            return null;
        }

        return reader.GetExcelDataType(i) switch
        {
            ExcelDataType.DateTime => reader.GetDateTime(i).ToString("O", CultureInfo.InvariantCulture),
            ExcelDataType.Numeric => reader.GetDouble(i).ToString("R", CultureInfo.InvariantCulture),
            ExcelDataType.Boolean => reader.GetBoolean(i) ? "true" : "false",
            _ => reader.GetString(i),
        };
    }
}
