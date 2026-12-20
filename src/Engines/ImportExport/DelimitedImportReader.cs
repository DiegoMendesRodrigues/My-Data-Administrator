using System.Text;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>CSV and TSV reader (RFC 4180: quoted fields, doubled quotes, line breaks inside quotes), the mirror of the writer.</summary>
internal sealed class DelimitedImportReader : IImportReader
{
    private readonly StreamReader _reader;
    private readonly char _delimiter;
    private readonly bool _hasHeader;
    private readonly List<string?> _current = [];
    private readonly StringBuilder _field = new();
    private string[] _columns = [];
    private long _line;
    private bool _pendingFirst;

    private DelimitedImportReader(StreamReader reader, char delimiter, bool hasHeader)
    {
        _reader = reader;
        _delimiter = delimiter;
        _hasHeader = hasHeader;
    }

    public IReadOnlyList<string> Columns => _columns;

    public IReadOnlyList<string?> Current => _current;

    public long LineNumber => _line;

    public static async Task<Result<IImportReader>> OpenAsync(Stream input, ImportFileOptions options, CancellationToken cancellationToken)
    {
        var encoding = options.Encoding == ImportEncoding.Latin1
            ? Encoding.Latin1
            : new UTF8Encoding(false, throwOnInvalidBytes: true);
        var reader = new DelimitedImportReader(
            new StreamReader(input, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024, leaveOpen: true),
            options.Delimiter ?? (options.Format == ImportFormat.Tsv ? '\t' : ','),
            options.HasHeader);
        var first = await reader.ReadRecordAsync(cancellationToken);
        if (first.IsFailure)
        {
            await reader.DisposeAsync();
            return first.IsCancelled ? Result<IImportReader>.Cancelled() : first.Error!;
        }

        if (first.Value is not { } record)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.file_empty", "The file has no rows.");
        }

        if (record.Count > ImportLimits.MaxColumns)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.too_many_columns", "The file has too many columns.");
        }

        if (options.HasHeader)
        {
            reader._columns = [.. record.Select((c, i) => string.IsNullOrWhiteSpace(c) ? "Column " + (i + 1) : c!.Trim())];
        }
        else
        {
            reader._columns = [.. Enumerable.Range(1, record.Count).Select(i => "Column " + i)];
            reader._pendingFirst = true;
            reader._current.Clear();
            reader._current.AddRange(record);
        }

        return reader;
    }

    public async ValueTask<Result<ImportReadResult>> ReadAsync(CancellationToken cancellationToken)
    {
        if (_pendingFirst)
        {
            _pendingFirst = false;
            return Check();
        }

        var read = await ReadRecordAsync(cancellationToken);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<ImportReadResult>.Cancelled() : read.Error!;
        }

        if (read.Value is not { } record)
        {
            return new ImportReadResult(ImportReadStatus.End);
        }

        _current.Clear();
        _current.AddRange(record);
        return Check();
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        return ValueTask.CompletedTask;
    }

    private Result<ImportReadResult> Check() =>
        _current.Count == _columns.Length
            ? new ImportReadResult(ImportReadStatus.Row)
            : new ImportReadResult(ImportReadStatus.RowError, "import.field_count");

    /// <summary>Reads one record; <c>null</c> at the end. A blank line is skipped.</summary>
    private async Task<Result<List<string?>?>> ReadRecordAsync(CancellationToken cancellationToken)
    {
        var record = new List<string?>();
        _field.Clear();
        var inQuotes = false;
        var wasQuoted = false;
        var any = false;
        var total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int c;
            try
            {
                c = _reader.Read();
            }
            catch (DecoderFallbackException)
            {
                return Error.Validation("import.encoding_invalid", "The file is not valid UTF-8; try the Latin-1 encoding.");
            }

            if (c < 0)
            {
                if (!any)
                {
                    return Result<List<string?>?>.Success(null);
                }

                if (inQuotes)
                {
                    return Error.Validation("import.unclosed_quote", "A quoted field is not closed.");
                }

                record.Add(Finish());
                _line++;
                return record;
            }

            var ch = (char)c;
            if (++total > ImportLimits.MaxRecordChars || _field.Length > ImportLimits.MaxFieldChars)
            {
                return Error.Validation("import.record_too_large", "A record or field is larger than the limit.");
            }

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (_reader.Peek() == '"')
                    {
                        _reader.Read();
                        _field.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    _field.Append(ch);
                }

                continue;
            }

            if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && _reader.Peek() == '\n')
                {
                    _reader.Read();
                }

                _line++;
                if (!any)
                {
                    continue;
                }

                record.Add(Finish());
                return record;
            }

            any = true;
            if (ch == '"' && _field.Length == 0 && !wasQuoted)
            {
                inQuotes = true;
                wasQuoted = true;
            }
            else if (ch == _delimiter)
            {
                record.Add(Finish());
                wasQuoted = false;
            }
            else
            {
                _field.Append(ch);
            }
        }
    }

    /// <summary>An empty field is "", which the use case maps to NULL or empty text by column.</summary>
    private string Finish()
    {
        var text = _field.ToString();
        _field.Clear();
        return text;
    }
}
