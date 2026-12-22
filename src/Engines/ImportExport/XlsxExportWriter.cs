using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;
using SpreadCheetah;
using SpreadCheetah.Styling;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// XLSX in a stream with SpreadCheetah (ADR-MDA-019): one worksheet, numbers and booleans as typed cells, dates as dates
/// with a cell format, everything else as text. Text is always a string cell, never a formula, so no formula protection
/// is needed. The only package of the engine that knows the library; swapping it means swapping this class.
/// </summary>
internal sealed class XlsxExportWriter(Stream output) : IExportWriter
{
    /// <summary>Rows of a worksheet, the header included.</summary>
    public const long MaxWorksheetRows = 1_048_576;

    private const int MaxCellText = 32_767;
    private const decimal MaxExactMantissa = 999_999_999_999_999m; // 15 digits, what a double keeps

    private readonly WarningCollector _warnings = new();
    private Spreadsheet? _sheet;
    private StyleId? _dateTime;
    private StyleId? _date;
    private string[] _names = [];
    private Cell[] _cells = [];
    private long _row;

    public IReadOnlyList<ExportWarningDto> Warnings => _warnings.ToList();

    public long? RowCapacity => MaxWorksheetRows - 1;

    public async Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        _names = [.. columns.Select(c => c.Name)];
        _sheet = await Spreadsheet.CreateNewAsync(output, cancellationToken: cancellationToken).ConfigureAwait(false);
        _dateTime = _sheet.AddStyle(new Style { Format = NumberFormat.Custom("yyyy-mm-dd hh:mm:ss") });
        _date = _sheet.AddStyle(new Style { Format = NumberFormat.Custom("yyyy-mm-dd") });
        await _sheet.StartWorksheetAsync("Data", token: cancellationToken).ConfigureAwait(false);
        await _sheet.AddRowAsync([.. _names.Select(n => new Cell(n))], cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteRowAsync(object?[] row, CancellationToken cancellationToken)
    {
        _row++;
        if (_cells.Length != row.Length)
        {
            _cells = new Cell[row.Length];
        }

        for (var i = 0; i < _cells.Length; i++)
        {
            _cells[i] = CellOf(row[i], _names[i]);
        }

        await _sheet!.AddRowAsync(_cells, cancellationToken).ConfigureAwait(false);
    }

    public async Task CompleteAsync(CancellationToken cancellationToken) =>
        await _sheet!.FinishAsync(cancellationToken).ConfigureAwait(false);

    public async ValueTask DisposeAsync()
    {
        if (_sheet is not null)
        {
            await _sheet.DisposeAsync().ConfigureAwait(false);
        }
    }

    private Cell CellOf(object? value, string column)
    {
        switch (value)
        {
            case null or DBNull:
                return new Cell((string?)null);
            case string s:
                return Text(s, column);
            case bool b:
                return new Cell(b);
            case byte or sbyte or short or ushort or int:
                return new Cell(Convert.ToInt32(value, CultureInfo.InvariantCulture));
            case uint or long:
                return new Cell(Convert.ToInt64(value, CultureInfo.InvariantCulture));
            case ulong ul:
                return ul <= long.MaxValue ? new Cell((long)ul) : Text(ul.ToString(CultureInfo.InvariantCulture), column);
            case float f:
                return Number(f, column);
            case double d:
                return Number(d, column);
            case decimal m:
                if (Mantissa(m) > MaxExactMantissa)
                {
                    _warnings.Add(column, "precision_loss", _row);
                }

                return new Cell(m);
            case DateTime dt:
                return dt.Year < 1900 ? Text(dt.ToString("O", CultureInfo.InvariantCulture), column) : new Cell(dt, _dateTime);
            case DateOnly date:
                return date.Year < 1900 ? Text(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), column) : new Cell(date.ToDateTime(TimeOnly.MinValue), _date);
            default:
                var text = ValueText.Of(value, out var warning);
                if (warning is not null)
                {
                    _warnings.Add(column, warning, _row);
                }

                return Text(text, column);
        }
    }

    private Cell Number(double value, string column)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            _warnings.Add(column, "non_finite_number", _row);
            return new Cell(value.ToString(CultureInfo.InvariantCulture));
        }

        return new Cell(value);
    }

    private Cell Text(string text, string column)
    {
        if (text.Length > MaxCellText)
        {
            _warnings.Add(column, "text_truncated", _row);
            text = text[..MaxCellText];
        }

        return new Cell(text);
    }

    /// <summary>The digits of the value as a whole number, without sign or decimal point.</summary>
    private static decimal Mantissa(decimal value)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);
        return new decimal(bits[0], bits[1], bits[2], isNegative: false, scale: 0);
    }
}
