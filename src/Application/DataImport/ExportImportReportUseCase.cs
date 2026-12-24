using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataImport;

/// <summary>
/// The report of an import, asked for by the user: every row of the file with its values and whether it went in. It reads
/// the file again (the values are never kept in memory) and writes through a temporary file.
/// </summary>
internal sealed class ExportImportReportUseCase(ISessionManager sessions, IImportReaderFactory readers, IExportWriterFactory writers) : IExportImportReportUseCase
{
    public async Task<Result<Unit>> ExecuteAsync(ImportReportExportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (string.IsNullOrWhiteSpace(request.OutputPath) || !Path.IsPathFullyQualified(request.OutputPath)
            || string.Equals(Path.GetFullPath(request.OutputPath), Path.GetFullPath(request.Source.FilePath), StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("import.report_path_invalid", "Choose another file for the report.");
        }

        var opened = ImportSupport.OpenFile(request.Source.FilePath);
        if (opened.IsFailure)
        {
            return opened.Error!;
        }

        await using var file = opened.Value;
        if (request.Report.FileHash != await ImportSupport.HashAsync(file, cancellationToken))
        {
            return Error.Validation("import.report_file_changed", "The imported file changed; the report cannot be built from it.");
        }

        var reading = await readers.OpenAsync(file, request.Source.Options, cancellationToken);
        if (reading.IsFailure)
        {
            return reading.IsCancelled ? Result<Unit>.Cancelled() : reading.Error!;
        }

        await using var reader = reading.Value;
        var temporary = Path.Combine(Path.GetDirectoryName(request.OutputPath)!, "." + Path.GetFileName(request.OutputPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var written = await WriteAsync(handle, request, reader, temporary, cancellationToken);
            if (written.IsFailure)
            {
                return written;
            }

            File.Move(temporary, request.OutputPath, overwrite: true);
            return Result.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.Validation("import.report_unwritable", "The report could not be saved.");
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private async Task<Result<Unit>> WriteAsync(
        SessionHandle handle, ImportReportExportRequest request, IImportReader reader, string path, CancellationToken cancellationToken)
    {
        var inserted = request.Report.InsertedLines?.ToHashSet() ?? [];
        var failures = (request.Report.Failures ?? []).GroupBy(f => f.Line).ToDictionary(g => g.Key, g => g.First());
        var labels = request.Labels;
        string[] header = [labels.Line, labels.Status, labels.Reason, .. reader.Columns];

        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous);
        IExportWriter? writer = null;
        StreamWriter? text = null;
        try
        {
            if (request.Format == ImportReportFormat.Txt)
            {
                text = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                foreach (var line in labels.Summary)
                {
                    await text.WriteLineAsync(line.AsMemory(), cancellationToken);
                }

                await text.WriteLineAsync();
                await text.WriteLineAsync(string.Join('\t', header.Select(Flat)).AsMemory(), cancellationToken);
            }
            else
            {
                var format = request.Format == ImportReportFormat.Csv ? ExportFormat.Csv : ExportFormat.Xlsx;
                var created = writers.Create(stream, format, new ExportOptions(), handle.Connector.LiteralFormatter);
                if (created.IsFailure)
                {
                    return created.Error!;
                }

                writer = created.Value;
                await writer.BeginAsync([.. header.Select(h => new ColumnDefinition(h, "text", typeof(string), true))], cancellationToken);
            }

            long rows = 0;
            while (true)
            {
                var read = await reader.ReadAsync(cancellationToken);
                if (read.IsFailure)
                {
                    return read.IsCancelled ? Result<Unit>.Cancelled() : read.Error!;
                }

                if (read.Value.Status == ImportReadStatus.End || (writer?.RowCapacity is { } capacity && rows >= capacity))
                {
                    break;
                }

                rows++;
                var line = reader.LineNumber;
                var failed = failures.GetValueOrDefault(line);
                var status = inserted.Contains(line) ? labels.Inserted : failed is null ? labels.NotProcessed : labels.NotInserted;
                var reason = failed is null ? string.Empty : failed.Column.Length == 0 ? failed.Reason : failed.Column + ": " + failed.Reason;
                var values = read.Value.Status == ImportReadStatus.RowError ? new string?[reader.Columns.Count] : [.. reader.Current];
                object?[] row = [line.ToString(CultureInfo.InvariantCulture), status, reason, .. values];
                if (writer is not null)
                {
                    await writer.WriteRowAsync(row, cancellationToken);
                }
                else
                {
                    await text!.WriteLineAsync(string.Join('\t', row.Select(v => Flat(v as string))).AsMemory(), cancellationToken);
                }
            }

            if (writer is not null)
            {
                await writer.CompleteAsync(cancellationToken);
            }

            return Result.Success();
        }
        finally
        {
            if (writer is not null)
            {
                await writer.DisposeAsync();
            }

            if (text is not null)
            {
                await text.DisposeAsync();
            }
        }
    }

    private static string Flat(string? value) => value?.ReplaceLineEndings(" ").Replace('\t', ' ') ?? string.Empty;
}
