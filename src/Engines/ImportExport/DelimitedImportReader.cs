using System.Text;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>CSV and TSV reader (RFC 4180: quoted fields, doubled quotes, line breaks inside quotes), the mirror of the writer.</summary>
internal sealed class DelimitedImportReader : IImportReader
{
    private readonly StreamReader _reader;
    private readonly char _delimiter;
    private readonly List<string?> _current = [];
    private readonly StringBuilder _field = new();
    private string[] _columns = [];
    private long _line;
    private bool _pendingFirst;

    private DelimitedImportReader(StreamReader reader, char delimiter)
    {
        _reader = reader;
        _delimiter = delimiter;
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
            options.Delimiter ?? (options.Format == ImportFormat.Tsv ? '\t' : ','));
        var first = reader.ReadRecord(cancellationToken);
        if (first.IsFailure)
        {
            await reader.DisposeAsync();
            return first.IsCancelled ? Result<IImportReader>.Cancelled() : first.Error!;
        }

        if (!first.Value)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.file_empty", "The file has no rows.");
        }

        if (reader._current.Count > ImportLimits.MaxColumns)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.too_many_columns", "The file has too many columns.");
        }

        if (options.HasHeader)
        {
            reader._columns = [.. reader._current.Select((c, i) => string.IsNullOrWhiteSpace(c) ? "Column " + (i + 1) : c!.Trim())];
        }
        else
        {
            reader._columns = [.. Enumerable.Range(1, reader._current.Count).Select(i => "Column " + i)];
            reader._pendingFirst = true;
        }

        return reader;
    }

    public ValueTask<Result<ImportReadResult>> ReadAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Read(cancellationToken));

    private Result<ImportReadResult> Read(CancellationToken cancellationToken)
    {
        if (_pendingFirst)
        {
            _pendingFirst = false;
            return Check();
        }

        var read = ReadRecord(cancellationToken);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<ImportReadResult>.Cancelled() : read.Error!;
        }

        return read.Value ? Check() : new ImportReadResult(ImportReadStatus.End);
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Reads one record; the text is decoded in blocks, so any step of the reader may find a byte that is not UTF-8.</summary>
    private Result<bool> ReadRecord(CancellationToken cancellationToken)
    {
        try
        {
            return ParseRecord(cancellationToken);
        }
        catch (DecoderFallbackException)
        {
            return Error.Validation("import.encoding_invalid", "The file is not valid UTF-8; try the Latin-1 encoding.");
        }
    }

    private Result<ImportReadResult> Check() =>
        _current.Count == _columns.Length
            ? new ImportReadResult(ImportReadStatus.Row)
            : new ImportReadResult(ImportReadStatus.RowError, "import.field_count");

    /// <summary>Reads one record into <see cref="_current"/>; <c>false</c> at the end. A blank line is skipped.</summary>
    private Result<bool> ParseRecord(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _current.Clear();
        _field.Clear();
        var inQuotes = false;
        var wasQuoted = false;
        var any = false;
        var total = 0;
        while (true)
        {
            var c = _reader.Read();
            if (c < 0)
            {
                if (!any)
                {
                    return false;
                }

                if (inQuotes)
                {
                    return Error.Validation("import.unclosed_quote", "A quoted field is not closed.");
                }

                _current.Add(Finish());
                _line++;
                return true;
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
                    // Only blank lines can keep this loop going without bound; a record has a size limit.
                    cancellationToken.ThrowIfCancellationRequested();
                    continue;
                }

                _current.Add(Finish());
                return true;
            }

            any = true;
            if (ch == '"' && _field.Length == 0 && !wasQuoted)
            {
                inQuotes = true;
                wasQuoted = true;
            }
            else if (ch == _delimiter)
            {
                _current.Add(Finish());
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
