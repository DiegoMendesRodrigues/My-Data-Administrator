using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// JSON (one array of flat objects) and JSON Lines reader. Numbers keep their text (no digit lost), booleans are
/// <c>true</c>/<c>false</c>, <c>null</c> is NULL; a nested object or array is a row error. The columns are the keys of
/// the first object; a later key that is not among them is a row error and a missing one is NULL.
/// </summary>
internal sealed class JsonImportReader : IImportReader
{
    private static readonly JsonSerializerOptions Options = new() { MaxDepth = 3 };

    private readonly IAsyncEnumerator<JsonElement>? _array;
    private readonly StreamReader? _lines;
    private readonly List<string?> _current = [];
    private string[] _columns = [];
    private Dictionary<string, int> _index = [];
    private bool[] _seen = [];
    private JsonElement? _first;
    private readonly char[] _buffer = new char[16 * 1024];
    private int _position;
    private int _length;
    private bool _afterCarriageReturn;
    private long _line;

    private JsonImportReader(IAsyncEnumerator<JsonElement>? array, StreamReader? lines)
    {
        _array = array;
        _lines = lines;
    }

    public IReadOnlyList<string> Columns => _columns;

    public IReadOnlyList<string?> Current => _current;

    public long LineNumber => _line;

    public static async Task<Result<IImportReader>> OpenAsync(Stream input, ImportFileOptions options, CancellationToken cancellationToken)
    {
        JsonImportReader reader;
        if (options.Format == ImportFormat.Json)
        {
            // The JSON parser only reads UTF-8.
            var utf8 = options.Encoding == ImportEncoding.Latin1
                ? Encoding.CreateTranscodingStream(input, Encoding.Latin1, Encoding.UTF8, leaveOpen: true)
                : input;
            reader = new JsonImportReader(
                JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(utf8, Options, cancellationToken).GetAsyncEnumerator(cancellationToken), null);
        }
        else
        {
            var encoding = options.Encoding == ImportEncoding.Latin1 ? Encoding.Latin1 : new UTF8Encoding(false, throwOnInvalidBytes: true);
            reader = new JsonImportReader(null, new StreamReader(input, encoding, true, 64 * 1024, leaveOpen: true));
        }

        var first = await reader.NextObjectAsync(cancellationToken);
        if (first.IsFailure)
        {
            await reader.DisposeAsync();
            return first.IsCancelled ? Result<IImportReader>.Cancelled() : first.Error!;
        }

        if (first.Value is not { } element)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.file_empty", "The file has no rows.");
        }

        string[] names;
        try
        {
            names = [.. element.EnumerateObject().Select(p => p.Name)];
        }
        catch (InvalidOperationException ex)
        {
            await reader.DisposeAsync();
            return UnreadableText(ex);
        }

        if (names.Length == 0 || names.Length > ImportLimits.MaxColumns || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            await reader.DisposeAsync();
            return Error.Validation("import.json_invalid", "The first object has no keys, too many keys or a repeated key.");
        }

        reader._columns = names;
        reader._index = names.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i, StringComparer.Ordinal);
        reader._seen = new bool[names.Length];
        reader._first = element;
        return reader;
    }

    public async ValueTask<Result<ImportReadResult>> ReadAsync(CancellationToken cancellationToken)
    {
        JsonElement element;
        if (_first is { } pending)
        {
            _first = null;
            element = pending;
        }
        else
        {
            var next = await NextObjectAsync(cancellationToken);
            if (next.IsFailure)
            {
                return next.IsCancelled ? Result<ImportReadResult>.Cancelled() : next.Error!;
            }

            if (next.Value is not { } found)
            {
                return new ImportReadResult(ImportReadStatus.End);
            }

            element = found;
        }

        try
        {
            return Fill(element);
        }
        catch (InvalidOperationException ex)
        {
            return UnreadableText(ex);
        }
    }

    // The parser accepts the bytes of a text without decoding them: what is not UTF-8, or half of a surrogate pair, only shows here.
    private static Error UnreadableText(InvalidOperationException ex) =>
        ex.InnerException is DecoderFallbackException
            ? Error.Validation("import.encoding_invalid", "The file is not valid UTF-8; try the Latin-1 encoding.")
            : Error.Validation("import.json_invalid", "The file is not valid JSON (or is nested too deep).");

    private ImportReadResult Fill(JsonElement element)
    {
        _current.Clear();
        CollectionsMarshal.SetCount(_current, _columns.Length);
        CollectionsMarshal.AsSpan(_current).Clear();
        Array.Clear(_seen);
        foreach (var property in element.EnumerateObject())
        {
            if (!_index.TryGetValue(property.Name, out var column))
            {
                return new ImportReadResult(ImportReadStatus.RowError, "import.unknown_key");
            }

            if (_seen[column])
            {
                return new ImportReadResult(ImportReadStatus.RowError, "import.duplicate_key");
            }

            _seen[column] = true;

            var value = property.Value;
            switch (value.ValueKind)
            {
                case JsonValueKind.Null:
                    break;
                case JsonValueKind.String:
                    _current[column] = value.GetString();
                    break;
                case JsonValueKind.Number:
                    _current[column] = value.GetRawText();
                    break;
                case JsonValueKind.True:
                    _current[column] = "true";
                    break;
                case JsonValueKind.False:
                    _current[column] = "false";
                    break;
                default:
                    return new ImportReadResult(ImportReadStatus.RowError, "import.value_nested");
            }
        }

        return new ImportReadResult(ImportReadStatus.Row);
    }

    public async ValueTask DisposeAsync()
    {
        if (_array is not null)
        {
            await _array.DisposeAsync();
        }

        _lines?.Dispose();
    }

    private async Task<Result<JsonElement?>> NextObjectAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_array is not null)
            {
                if (!await _array.MoveNextAsync())
                {
                    return Result<JsonElement?>.Success(null);
                }

                _line++;
                return _array.Current.ValueKind == JsonValueKind.Object
                    ? _array.Current
                    : Error.Validation("import.json_invalid", "The file must be an array of objects.");
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = await ReadLineAsync(cancellationToken);
                if (text is null)
                {
                    return Result<JsonElement?>.Success(null);
                }

                _line++;
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 3 });
                return document.RootElement.ValueKind == JsonValueKind.Object
                    ? document.RootElement.Clone()
                    : Error.Validation("import.json_invalid", "Each line must be a JSON object.");
            }
        }
        catch (RecordTooLargeException)
        {
            return Error.Validation("import.record_too_large", "A record is larger than the limit.");
        }
        catch (JsonException)
        {
            return Error.Validation("import.json_invalid", "The file is not valid JSON (or is nested too deep).");
        }
        catch (DecoderFallbackException)
        {
            return Error.Validation("import.encoding_invalid", "The file is not valid UTF-8; try the Latin-1 encoding.");
        }
        catch (InvalidOperationException)
        {
            return Error.Validation("import.json_invalid", "The file must be an array of objects.");
        }
    }

    /// <summary>The next line, ended by LF, CR or CRLF; null at the end. It stops at the record limit instead of reading a line of any size.</summary>
    private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        StringBuilder? line = null;
        while (true)
        {
            if (_position == _length)
            {
                _length = await _lines!.ReadAsync(_buffer, cancellationToken);
                _position = 0;
                if (_length == 0)
                {
                    return line?.ToString();
                }
            }

            if (_afterCarriageReturn)
            {
                _afterCarriageReturn = false;
                if (_buffer[_position] == '\n')
                {
                    _position++;
                    continue;
                }
            }

            line ??= new StringBuilder();
            var end = _buffer.AsSpan(_position, _length - _position).IndexOfAny('\r', '\n');
            var count = end < 0 ? _length - _position : end;
            if (line.Length + count > ImportLimits.MaxRecordChars)
            {
                throw new RecordTooLargeException();
            }

            line.Append(_buffer, _position, count);
            _position += count;
            if (end >= 0)
            {
                _afterCarriageReturn = _buffer[_position++] == '\r';
                return line.ToString();
            }
        }
    }

    private sealed class RecordTooLargeException : Exception;
}
