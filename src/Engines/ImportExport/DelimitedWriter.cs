using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>
/// CSV (RFC 4180: CRLF, double quotes doubled, fields with the separator, quote or line break quoted) and TSV (same rules
/// with a tab). A header or text that starts with <c>= + - @</c>, a tab or a line break would run as a formula in a spreadsheet:
/// with <see cref="ExportOptions.ProtectFormulas"/> it gets an apostrophe prefix and counts as a warning.
/// </summary>
internal sealed class DelimitedWriter(Stream output, char separator, ExportOptions options) : IExportWriter
{
    private readonly StreamWriter _writer = new(output, new UTF8Encoding(options.Bom), 64 * 1024, leaveOpen: true) { NewLine = "\r\n" };
    private readonly WarningCollector _warnings = new();
    private readonly StringBuilder _line = new();
    private string[] _names = [];
    private long _row;

    public IReadOnlyList<ExportWarningDto> Warnings => _warnings.ToList();

    public async Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        _names = [.. columns.Select(c => c.Name)];
        if (options.Header)
        {
            var line = new StringBuilder();
            for (var i = 0; i < _names.Length; i++)
            {
                if (i > 0)
                {
                    line.Append(separator);
                }

                Field(line, _names[i], options.ProtectFormulas && LooksLikeFormula(_names[i]));
            }

            await _writer.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
        }
        else if (options.Bom)
        {
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task WriteRowAsync(object?[] row, CancellationToken cancellationToken)
    {
        _row++;
        var line = _line.Clear();
        for (var i = 0; i < row.Length; i++)
        {
            if (i > 0)
            {
                line.Append(separator);
            }

            if (row[i] is null or DBNull)
            {
                continue;
            }

            var text = ValueText.Of(row[i]!, out var warning);
            if (warning is not null)
            {
                _warnings.Add(_names[i], warning, _row);
            }

            var protect = options.ProtectFormulas && (row[i] is string or char || warning is not null) && LooksLikeFormula(text);
            if (protect)
            {
                _warnings.Add(_names[i], "formula_protected", _row);
            }

            Field(line, text, protect);
        }

        if (line.Length == 0)
        {
            // The only column is empty: a blank line is not a record, so readers (the import too) would lose the row.
            line.Append("\"\"");
        }

        await _writer.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
    }

    public Task CompleteAsync(CancellationToken cancellationToken) => _writer.FlushAsync(cancellationToken);

    public ValueTask DisposeAsync() => _writer.DisposeAsync();

    private static bool LooksLikeFormula(string text) => text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n';

    private void Field(StringBuilder line, string text, bool protect)
    {
        if (protect)
        {
            text = "'" + text;
        }

        var quote = text.AsSpan().IndexOfAny([separator, '"', '\r', '\n']) >= 0;
        if (!quote)
        {
            line.Append(text);
            return;
        }

        line.Append('"').Append(text.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
    }
}
