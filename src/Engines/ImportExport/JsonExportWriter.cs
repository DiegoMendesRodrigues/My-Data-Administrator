using System.Globalization;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// JSON (one array of objects) or JSON Lines (one object per line) with <see cref="Utf8JsonWriter"/>: numbers stay numbers,
/// dates are ISO 8601 text, bytes are Base64, null is null. The writer flushes to the stream as it fills.
/// </summary>
internal sealed class JsonExportWriter(Stream output, bool lines) : IExportWriter
{
    private const int FlushThreshold = 64 * 1024;

    private readonly Utf8JsonWriter _json = new(output, new JsonWriterOptions { Indented = false, SkipValidation = lines });
    private readonly WarningCollector _warnings = new();
    private string[] _names = [];
    private long _row;

    public IReadOnlyList<ExportWarningDto> Warnings => _warnings.ToList();

    public Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        _names = [.. columns.Select(c => c.Name)];
        if (!lines)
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
        if (lines)
        {
            await _json.FlushAsync(cancellationToken).ConfigureAwait(false);
            output.WriteByte((byte)'\n');
            _json.Reset(output);
        }
        else if (_json.BytesPending >= FlushThreshold)
        {
            await _json.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        if (!lines)
        {
            _json.WriteEndArray();
        }

        await _json.FlushAsync(cancellationToken).ConfigureAwait(false);
        if (!lines)
        {
            output.WriteByte((byte)'\n');
        }
    }

    public ValueTask DisposeAsync() => _json.DisposeAsync();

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
