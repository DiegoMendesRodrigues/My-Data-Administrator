using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Application.DataTransfer;

internal sealed class OperationReportUseCase(IExportWriterFactory writers) : IOperationReportUseCase
{
    public async Task<Result<Unit>> SaveAsync(OperationReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Path) || !System.IO.Path.IsPathFullyQualified(request.Path))
        {
            return Error.Validation("report.path_invalid", "Choose a file for the report.");
        }

        using var file = new AtomicFile(request.Path);
        try
        {
            var stream = new FileStream(file.TemporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                if (request.Format == OperationReportFormat.Txt)
                {
                    var text = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    await using (text.ConfigureAwait(false))
                    {
                        foreach (var line in request.Summary.Append(string.Empty).Append(Line(request.Header)).Concat(request.Rows.Select(Line)))
                        {
                            await text.WriteLineAsync(line.AsMemory(), cancellationToken);
                        }
                    }
                }
                else
                {
                    var format = request.Format == OperationReportFormat.Csv ? ExportFormat.Csv : ExportFormat.Xlsx;
                    var created = writers.Create(stream, format, new ExportOptions(), NoLiterals.Instance);
                    if (created.IsFailure)
                    {
                        return created.Error!;
                    }

                    var writer = created.Value;
                    await using (writer.ConfigureAwait(false))
                    {
                        await writer.BeginAsync([.. request.Header.Select(h => new ColumnDefinition(h, "text", typeof(string), true))], cancellationToken);
                        foreach (var row in request.Rows)
                        {
                            await writer.WriteRowAsync([.. row], cancellationToken);
                        }

                        await writer.CompleteAsync(cancellationToken);
                    }
                }
            }

            file.Commit();
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.Validation("report.unwritable", "The report could not be saved.");
        }
    }

    private static string Line(IReadOnlyList<string> values) => string.Join('\t', values.Select(v => v.ReplaceLineEndings(" ").Replace('\t', ' ')));

    // Only the INSERT format writes literals, and a report is never one.
    private sealed class NoLiterals : ISqlLiteralFormatter
    {
        public static readonly NoLiterals Instance = new();

        public string QuoteIdentifier(string name) => throw new NotSupportedException();

        public string? QuoteObject(string objectId) => throw new NotSupportedException();

        public string FormatLiteral(object? value, out string? warning) => throw new NotSupportedException();
    }
}
