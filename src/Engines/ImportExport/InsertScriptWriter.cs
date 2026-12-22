using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Contracts.Export;

namespace MyDataAdministrator.Engines.ImportExport;

/// <summary>One <c>INSERT</c> statement per row, ending in <c>;</c>, with the literals of the connector's dialect.</summary>
internal sealed class InsertScriptWriter(Stream output, string target, ISqlLiteralFormatter literals) : IExportWriter
{
    private readonly StreamWriter _writer = new(output, new UTF8Encoding(false), 64 * 1024, leaveOpen: true) { NewLine = "\n" };
    private readonly WarningCollector _warnings = new();
    private readonly StringBuilder _line = new();
    private string[] _names = [];
    private string _prefix = string.Empty;
    private long _row;

    public IReadOnlyList<ExportWarningDto> Warnings => _warnings.ToList();

    public Task BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
    {
        _names = [.. columns.Select(c => c.Name)];
        _prefix = "INSERT INTO " + target + " (" + string.Join(", ", _names.Select(literals.QuoteIdentifier)) + ") VALUES (";
        return Task.CompletedTask;
    }

    public async Task WriteRowAsync(object?[] row, CancellationToken cancellationToken)
    {
        _row++;
        var line = _line.Clear().Append(_prefix);
        for (var i = 0; i < row.Length; i++)
        {
            if (i > 0)
            {
                line.Append(", ");
            }

            line.Append(literals.FormatLiteral(row[i], out var warning));
            if (warning is not null)
            {
                _warnings.Add(_names[i], warning, _row);
            }
        }

        line.Append(");");
        await _writer.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
    }

    public Task CompleteAsync(CancellationToken cancellationToken) => _writer.FlushAsync(cancellationToken);

    public ValueTask DisposeAsync() => _writer.DisposeAsync();
}
