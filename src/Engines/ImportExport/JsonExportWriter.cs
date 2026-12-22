using System.Buffers;
using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// JSON (one array of objects) or JSON Lines (one object per line) with <see cref="Utf8JsonWriter"/>: numbers stay numbers,
/// dates are ISO 8601 text, bytes are Base64, null is null. Rows gather in memory and reach the stream in blocks, not one by one.
/// </summary>
internal sealed class JsonExportWriter : IExportWriter
{
    private const int FlushThreshold = 64 * 1024;

    private readonly Stream _output;
    private readonly bool _lines;
    private readonly ArrayBufferWriter<byte> _buffer;
    private readonly Utf8JsonWriter _json;
    private readonly WarningCollector _warnings = new();
    private string[] _names = [];
    private long _row;

    public JsonExportWriter(Stream output, bool lines)
    {
        _output = output;
        _lines = lines;
        _buffer = new ArrayBufferWriter<byte>(FlushThreshold);
        _json = new Utf8JsonWriter(_buffer, new JsonWriterOptions { Indented = false, SkipValidation = lines });
    }

    public IReadOnlyList<ExportWarningDto> Warnings => _warnings.ToList();

    public Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        _names = [.. columns.Select(c => c.Name)];
        if (!_lines)
        {
            _json.WriteStartArray();
        }

        return Task.CompletedTask;
    }

    public async Task WriteRowAsync(object?[] row, CancellationToken cancellationToken)
    {
        _row++;
        _json.WriteStartObject();
        for (var i = 0; i < row.Length; i++)
        {
            _json.WritePropertyName(_names[i]);
            WriteValue(row[i], _names[i]);
        }

        _json.WriteEndObject();
        if (_lines)
        {
            EndLine();
            _json.Reset();
        }

        if (_buffer.WrittenCount + _json.BytesPending >= FlushThreshold)
        {
            await WriteBufferAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        if (!_lines)
        {
            _json.WriteEndArray();
            EndLine();
        }

        await WriteBufferAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _json.DisposeAsync();

    private void EndLine()
    {
        _json.Flush();
        _buffer.GetSpan(1)[0] = (byte)'\n';
        _buffer.Advance(1);
    }

    private async Task WriteBufferAsync(CancellationToken cancellationToken)
    {
        _json.Flush();
        await _output.WriteAsync(_buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
        _buffer.ResetWrittenCount();
    }

    private void WriteValue(object? value, string column)
    {
        switch (value)
        {
            case null or DBNull:
                _json.WriteNullValue();
                break;
            case string s:
                _json.WriteStringValue(s);
                break;
            case bool b:
                _json.WriteBooleanValue(b);
                break;
            case decimal d:
                _json.WriteNumberValue(d);
                break;
            case double dbl:
                if (double.IsNaN(dbl) || double.IsInfinity(dbl))
                {
                    _warnings.Add(column, "non_finite_number", _row);
                    _json.WriteStringValue(dbl.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    _json.WriteNumberValue(dbl);
                }

                break;
            case float f:
                if (float.IsNaN(f) || float.IsInfinity(f))
                {
                    _warnings.Add(column, "non_finite_number", _row);
                    _json.WriteStringValue(f.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    _json.WriteNumberValue(f);
                }

                break;
            case byte or sbyte or short or ushort or int or uint:
                _json.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            case long l:
                _json.WriteNumberValue(l);
                break;
            case ulong ul:
                _json.WriteNumberValue(ul);
                break;
            default:
                var text = ValueText.Of(value, out var warning);
                if (warning is not null)
                {
                    _warnings.Add(column, warning, _row);
                }

                _json.WriteStringValue(text);
                break;
        }
    }
}
