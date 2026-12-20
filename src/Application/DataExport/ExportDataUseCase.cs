using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Export;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.DataExport;

/// <summary>
/// Exports a table, a view or the result of one read statement to a file, row by row (RF-MDA-031, ADR-MDA-019).
/// Like the grid it is a read generated or checked here: it does not go through the editor's execution flow (no
/// history, no confirmation, no audit, which only records writes), but it honours the capability, the session
/// lifetime and the read-only intent, and refuses text the classifier does not see as one read. The file is written
/// beside its destination and renamed at the end, so a failure or a cancellation never leaves a partial file.
/// </summary>
internal sealed class ExportDataUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IExportWriterFactory writers,
    QueryExecutionLimits limits) : IExportDataUseCase
{
    /// <summary>Rows between two progress reports.</summary>
    public const int ProgressEveryRows = 10_000;

    public async Task<Result<ExportReportDto>> ExecuteAsync(
        ExportRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hasObject = !string.IsNullOrWhiteSpace(request.ObjectId);
        var hasSql = !string.IsNullOrWhiteSpace(request.Sql);
        if (hasObject == hasSql || request.MaxRows is <= 0)
        {
            return Error.Validation("export.request_invalid", "Export either one table or view, or one query.");
        }

        if (string.IsNullOrWhiteSpace(request.FilePath) || !Path.IsPathFullyQualified(request.FilePath))
        {
            return Error.Validation("export.path_invalid", "The export file path is not valid.");
        }

        var directory = Path.GetDirectoryName(request.FilePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return Error.Validation("export.directory_missing", "The folder of the export file does not exist.");
        }

        if (!request.Overwrite && File.Exists(request.FilePath))
        {
            return Error.Conflict("export.file_exists", "The export file already exists.");
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.DataExport).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataExport);
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                return await RunAsync(handle, request, progress, linked.Token);
            }
            catch (OperationCanceledException)
            {
                return Result<ExportReportDto>.Cancelled();
            }
        }
    }

    private static string TemporaryPath(string path) =>
        Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");

    private async Task<Result<DatabaseCommand>> BuildCommandAsync(SessionHandle handle, ExportRequest request, CancellationToken cancellationToken)
    {
        DatabaseCommand command;
        if (request.ObjectId is { Length: > 0 } objectId)
        {
            var loaded = await BrowseTableDataUseCase.LoadColumnsAsync(handle, objectId, request.Columns, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.IsCancelled ? Result<DatabaseCommand>.Cancelled() : loaded.Error!;
            }

            var converted = BrowseTableDataUseCase.ConvertFilters(loaded.Value, request.Filters);
            if (converted.IsFailure)
            {
                return converted.Error!;
            }

            var columns = loaded.Value.Select(c => new BrowseColumn(c.Name, c.IsPrimaryKey, c.Kind)).ToArray();
            var built = handle.Connector.DataBrowser.BuildReadAllCommand(
                new DataPageQuery(objectId, columns, request.Sort, converted.Value, PageSize: 1, AfterKey: null, Offset: 0));
            if (built.IsFailure)
            {
                return built.Error!;
            }

            command = built.Value;
        }
        else
        {
            var sql = request.Sql!;
            if (sql.Length > limits.MaxSqlLength)
            {
                return ApplicationErrors.SqlTooLong(limits.MaxSqlLength);
            }

            var split = splitter.Split(dialects.Resolve(handle.Context.ConnectorId.Value).Id, sql);
            if (split.Statements.Count != 1 || !split.IsComplete || split.HasBatchRepeat)
            {
                return Error.Validation("export.requires_single_read", "Only one read statement can be exported.");
            }

            command = new DatabaseCommand(sql, new Dictionary<string, object?>(), null, true);
        }

        command = command with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return request.ObjectId is null
                ? Error.Validation("export.requires_single_read", "Only one read statement can be exported.")
                : new Error("export.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        return command;
    }

    private async Task<Result<ExportReportDto>> RunAsync(
        SessionHandle handle,
        ExportRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var options = request.Options;
        var literals = handle.Connector.LiteralFormatter;
        if (request.Format == ExportFormat.Insert)
        {
            var target = request.ObjectId is { Length: > 0 } id
                ? literals.QuoteObject(id)
                : string.IsNullOrWhiteSpace(options.InsertTarget) ? null : literals.QuoteIdentifier(options.InsertTarget.Trim());
            if (target is null)
            {
                return Error.Validation("export.insert_target_required", "The INSERT export needs the name of the target table.");
            }

            options = options with { InsertTarget = target };
        }

        var built = await BuildCommandAsync(handle, request, cancellationToken);
        if (built.IsFailure)
        {
            return built.IsCancelled ? Result<ExportReportDto>.Cancelled() : built.Error!;
        }

        var temporary = TemporaryPath(request.FilePath);
        var started = Stopwatch.GetTimestamp();
        try
        {
            long bytes;
            ExportSink sink;
            Result<StreamSummary> streamed;
            var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (stream.ConfigureAwait(false))
            {
                var created = writers.Create(stream, request.Format, options, literals);
                if (created.IsFailure)
                {
                    return created.Error!;
                }

                var writer = created.Value;
                await using (writer.ConfigureAwait(false))
                {
                    sink = new ExportSink(writer, request.MaxRows is { } m && writer.RowCapacity is { } c ? Math.Min(m, c) : request.MaxRows ?? writer.RowCapacity, progress);
                    streamed = await handle.Connector.StreamingExecutor.StreamAsync(handle.Session, built.Value, sink, cancellationToken);
                    if (streamed.IsFailure)
                    {
                        return streamed.IsCancelled ? Result<ExportReportDto>.Cancelled() : streamed.Error!;
                    }

                    if (!sink.Started)
                    {
                        return new Error("export.no_result", "The server returned no result set.", ErrorCategory.Provider);
                    }

                    await writer.CompleteAsync(cancellationToken);
                    sink.Warnings = writer.Warnings;
                    if (sink.LimitReached && writer.RowCapacity is { } capacity && sink.Rows >= capacity)
                    {
                        sink.Warnings = [.. sink.Warnings, new ExportWarningDto(string.Empty, "format_row_limit", 1, sink.Rows)];
                    }
                }

                await stream.FlushAsync(cancellationToken);
                bytes = stream.Length;
            }

            File.Move(temporary, request.FilePath, request.Overwrite);
            progress?.Report(new OperationProgress("completed", sink.Rows, null, null));
            return new ExportReportDto(sink.Rows, sink.LimitReached, bytes, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, sink.Warnings);
        }
        catch (IOException ex)
        {
            return new Error("export.io_failed", ex.Message, ErrorCategory.Dependency);
        }
        catch (UnauthorizedAccessException)
        {
            return new Error("export.access_denied", "The export file cannot be written: access denied.", ErrorCategory.Dependency);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file is harmless; the export outcome stands.
        }
    }

    private sealed class ExportSink(IExportWriter writer, long? maxRows, IProgress<OperationProgress>? progress) : IRowSink
    {
        public bool Started { get; private set; }

        public long Rows { get; private set; }

        public bool LimitReached { get; private set; }

        public IReadOnlyList<ExportWarningDto> Warnings { get; set; } = [];

        public async ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            Started = true;
            await writer.BeginAsync(columns, cancellationToken).ConfigureAwait(false);
        }

        public async ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            if (maxRows is { } max && Rows >= max)
            {
                LimitReached = true;
                return false;
            }

            await writer.WriteRowAsync(row, cancellationToken).ConfigureAwait(false);
            Rows++;
            if (Rows % ProgressEveryRows == 0)
            {
                progress?.Report(new OperationProgress("exporting", Rows, null, null));
            }

            return true;
        }
    }
}
