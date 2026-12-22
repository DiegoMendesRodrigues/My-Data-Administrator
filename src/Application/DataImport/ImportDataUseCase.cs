using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Import;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Import;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.DataImport;

/// <summary>
/// Imports a file into a table (RF-MDA-032, RN-MDA-009, ADR-MDA-019). The first call only analyses: it reads the whole
/// file, converts every row and returns the impact summary with a confirmation, touching nothing. The token is tied to
/// the SHA-256 of the file, the mapping and the options, so a changed file or mapping needs a new analysis; with a valid
/// token and a transactional database the file is not analysed again, since applying repeats every check. Applying
/// runs one INSERT per row in one transaction: a database error or a cancellation undoes everything. "Skip" only skips
/// rows that cannot be converted. Nothing goes to the SQL history; the audit trail keeps counts and the hash, never values.
/// </summary>
internal sealed class ImportDataUseCase(
    ISessionManager sessions,
    IImportReaderFactory readers,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits) : IImportDataUseCase
{
    private const int MaxLinesPerError = 10;

    public async Task<Result<ImportReportDto>> ExecuteAsync(
        ImportRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ObjectId) || request.BatchSize is < 1 or > 10_000 || request.MaxRows is <= 0 || request.MaxErrors < 0)
        {
            return Error.Validation("import.request_invalid", "The import request is not valid.");
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.DataImport).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataImport);
        }

        var transactional = handle.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable();
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write, new SqlRiskFacts(StatementRisk.None, TargetOf(request.ObjectId)), handle.Context.Environment, handle.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, string.Empty, 0,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, "data.import"));
            return ApplicationErrors.ReadOnlyViolation;
        }

        var columns = await BrowseTableDataUseCase.LoadColumnsAsync(handle, request.ObjectId, null, cancellationToken);
        if (columns.IsFailure)
        {
            return columns.IsCancelled ? Result<ImportReportDto>.Cancelled() : columns.Error!;
        }

        var opened = ImportSupport.OpenFile(request.FilePath);
        if (opened.IsFailure)
        {
            return opened.Error!;
        }

        await using var file = opened.Value;
        var fileHash = await ImportSupport.HashAsync(file, cancellationToken);
        var hash = HashOf(request, file.Length, fileHash);

        var stopwatch = Stopwatch.StartNew();
        var confirmed = request.ConfirmationToken is not null && confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash);

        // The token proves that this same file passed the analysis. Without a transaction the check still runs first, as nothing can be undone.
        if (!confirmed || !transactional)
        {
            var analysis = await RunAsync(handle, request, columns.Value, file, transactional, null, progress, cancellationToken);
            if (analysis.IsFailure)
            {
                return analysis.IsCancelled ? Result<ImportReportDto>.Cancelled() : analysis.Error!;
            }

            var summary = analysis.Value.Summary;
            if (analysis.Value.Fatal is { } fatal)
            {
                return Report(false, summary, 0, transactional, fatal.Code, fatal.Message, null, stopwatch, null);
            }

            if (!confirmed)
            {
                var ticket = confirmationTokens.Issue(request.SessionId, hash);
                var prompt = new ConfirmationRequestDto(
                    ticket.Token, assessment.Target, StatementIntent.Write.ToString(), false,
                    handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
                return Report(false, summary, 0, transactional, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, stopwatch, prompt);
            }
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            Result<ImportReportDto> outcome;
            try
            {
                file.Position = 0;
                outcome = await ApplyAsync(handle, request, columns.Value, file, transactional, progress, stopwatch, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                outcome = Result<ImportReportDto>.Cancelled();
            }

            var (auditOutcome, errorCode, count) = outcome.IsFailure
                ? (outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Error?.Code, 0L)
                : outcome.Value.Applied
                    ? (AuditOutcome.Succeeded, null, outcome.Value.RowsInserted)
                    : (AuditOutcome.Failed, outcome.Value.ErrorCode, outcome.Value.RowsInserted);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash, (int)Math.Min(count, int.MaxValue),
                auditOutcome, errorCode, "data.import"));
            return outcome;
        }
    }

    private static string TargetOf(string objectId)
    {
        var parts = objectId.Split('/');
        return parts.Length > 1 ? string.Join('.', parts[1..]) : objectId;
    }

    /// <summary>Canonical hash of everything the user confirmed.</summary>
    internal static string HashOf(ImportRequest request, long fileLength, string fileHash)
    {
        var text = new StringBuilder();
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        Add(request.ObjectId);
        Add(request.Options.Format.ToString());
        Add(request.Options.HasHeader.ToString());
        Add(request.Options.Delimiter?.ToString());
        Add(request.Options.Encoding.ToString());
        Add(request.Options.Sheet);
        Add(request.Options.EmptyTextIsNull.ToString());
        foreach (var m in request.Mapping)
        {
            Add(m.SourceIndex.ToString(CultureInfo.InvariantCulture));
            Add(m.TargetColumn);
        }

        Add(request.Policy.ToString());
        Add((request.MaxRows ?? ImportSupport.DefaultMaxRows).ToString(CultureInfo.InvariantCulture));
        Add(request.MaxErrors.ToString(CultureInfo.InvariantCulture));
        Add(fileLength.ToString(CultureInfo.InvariantCulture));
        Add(fileHash);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static Result<ImportReportDto> Report(
        bool applied, ImportAnalysisDto analysis, long inserted, bool transactional, string? code, string? message, long? failedLine,
        Stopwatch stopwatch, ConfirmationRequestDto? confirmation) =>
        new ImportReportDto(
            applied, analysis.RowsRead, inserted, analysis.RowsInvalid, transactional, code, message, failedLine,
            stopwatch.ElapsedMilliseconds, analysis, confirmation);

    private async Task<Result<ImportReportDto>> ApplyAsync(
        SessionHandle handle, ImportRequest request, IReadOnlyList<BrowseColumnDto> columns, FileStream file, bool transactional,
        IProgress<OperationProgress>? progress, Stopwatch stopwatch, CancellationToken cancellationToken)
    {
        if (transactional)
        {
            var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return begun.IsCancelled ? Result<ImportReportDto>.Cancelled() : begun.Error!;
            }
        }

        long inserted = 0;
        try
        {
            var pass = await RunAsync(handle, request, columns, file, transactional, async (command, line, rowCount) =>
            {
                var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
                if (executed.IsCancelled)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                if (executed.IsFailure)
                {
                    return new PassFatal(executed.Error!.Code, executed.Error.Message, line);
                }

                if (executed.Value.RowsAffected != rowCount)
                {
                    return new PassFatal("import.row_not_inserted", "The database did not insert exactly the rows sent.", line);
                }

                inserted += rowCount;
                return null;
            }, progress, cancellationToken);
            if (pass.IsFailure)
            {
                if (transactional)
                {
                    _ = await handle.Session.RollbackAsync(CancellationToken.None);
                }

                return pass.IsCancelled ? Result<ImportReportDto>.Cancelled() : pass.Error!;
            }

            if (pass.Value.Fatal is { } fatal)
            {
                if (transactional)
                {
                    _ = await handle.Session.RollbackAsync(CancellationToken.None);
                    inserted = 0;
                }

                return Report(false, pass.Value.Summary, inserted, transactional, fatal.Code, fatal.Message, fatal.Line, stopwatch, null);
            }

            if (transactional)
            {
                var committed = await handle.Session.CommitAsync(cancellationToken);
                if (committed.IsFailure)
                {
                    _ = await handle.Session.RollbackAsync(CancellationToken.None);
                    return Report(false, pass.Value.Summary, 0, true, committed.Error!.Code, committed.Error.Message, null, stopwatch, null);
                }
            }

            return Report(true, pass.Value.Summary, inserted, transactional, null, null, null, stopwatch, null);
        }
        catch
        {
            // Also for a file that stops being readable: the session must never be left inside the transaction.
            if (transactional)
            {
                _ = await handle.Session.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    private sealed record PassFatal(string Code, string Message, long? Line);

    private sealed record PassResult(ImportAnalysisDto Summary, PassFatal? Fatal);

    private sealed class ErrorAggregate
    {
        public long Count { get; set; }

        public List<long> Lines { get; } = [];
    }

    /// <summary>
    /// Reads the whole file and converts every row. Without <paramref name="insert"/> it is the analysis; with it, every
    /// valid row is built into an INSERT and handed over, and the first fatal answer stops the pass.
    /// </summary>
    private async Task<Result<PassResult>> RunAsync(
        SessionHandle handle, ImportRequest request, IReadOnlyList<BrowseColumnDto> columns, FileStream file, bool transactional,
        Func<DatabaseCommand, long, int, Task<PassFatal?>>? insert, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        file.Position = 0;
        var opened = await readers.OpenAsync(file, request.Options, cancellationToken);
        if (opened.IsFailure)
        {
            return opened.IsCancelled ? Result<PassResult>.Cancelled() : opened.Error!;
        }

        await using var reader = opened.Value;
        if (ImportSupport.ValidateMapping(request.Mapping, columns, reader.Columns.Count) is { } invalid)
        {
            return invalid;
        }

        var mapped = request.Mapping.Select(m => (m.SourceIndex, Column: columns.First(c => c.Name == m.TargetColumn))).ToArray();
        var target = new DataEditTarget(request.ObjectId, [.. columns.Select(c => c.Name)], []);
        var maxRows = request.MaxRows ?? ImportSupport.DefaultMaxRows;
        PassFatal? fatal = null;
        var columnNames = mapped.Select(m => m.Column.Name).ToArray();
        var rowsPerInsert = insert is null ? 1 : handle.Connector.DataEditor.MaxRowsPerInsert(columnNames.Length);
        var batch = new List<IReadOnlyList<object?>>(rowsPerInsert);
        long batchFirstLine = 0;

        // Sends the rows gathered so far as one multi-row INSERT (ADR-MDA-022); a failure carries the line of the first row of the batch.
        async Task<Result<Unit>> FlushAsync()
        {
            if (batch.Count == 0)
            {
                return Result.Success();
            }

            var built = handle.Connector.DataEditor.BuildInsertBatch(target, columnNames, batch);
            if (built.IsFailure)
            {
                return built.Error!;
            }

            var count = batch.Count;
            batch.Clear();
            fatal = await insert!(built.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds }, batchFirstLine, count);
            return Result.Success();
        }
        var errors = new Dictionary<(string Column, string Code), ErrorAggregate>();
        long read = 0, valid = 0, invalidRows = 0;
        var truncated = false;
        void NoteError(string column, string code, long line)
        {
            if (!errors.TryGetValue((column, code), out var aggregate))
            {
                errors[(column, code)] = aggregate = new ErrorAggregate();
            }

            aggregate.Count++;
            if (aggregate.Lines.Count < MaxLinesPerError)
            {
                aggregate.Lines.Add(line);
            }
        }

        while (fatal is null)
        {
            var status = await reader.ReadAsync(cancellationToken);
            if (status.IsFailure)
            {
                return status.IsCancelled ? Result<PassResult>.Cancelled() : status.Error!;
            }

            if (status.Value.Status == ImportReadStatus.End)
            {
                break;
            }

            if (read >= maxRows)
            {
                truncated = true;
                break;
            }

            read++;
            var line = reader.LineNumber;
            if (status.Value.Status == ImportReadStatus.RowError)
            {
                invalidRows++;
                NoteError("(row)", status.Value.ErrorCode!, line);
            }
            else
            {
                var values = insert is null ? null : new object?[mapped.Length];
                var rowOk = true;
                for (var i = 0; i < mapped.Length; i++)
                {
                    var (source, column) = mapped[i];
                    var (value, code) = ImportSupport.ConvertValue(column.Kind, reader.Current[source], request.Options.EmptyTextIsNull);
                    if (code is not null)
                    {
                        NoteError(column.Name, code, line);
                        rowOk = false;
                    }
                    else if (values is not null)
                    {
                        values[i] = value;
                    }
                }

                if (rowOk)
                {
                    valid++;
                    if (values is not null)
                    {
                        if (batch.Count == 0)
                        {
                            batchFirstLine = line;
                        }

                        batch.Add(values);
                        if (batch.Count >= rowsPerInsert && await FlushAsync() is { IsFailure: true } failed)
                        {
                            return failed.Error!;
                        }
                    }
                }
                else
                {
                    invalidRows++;
                }
            }

            if (invalidRows > 0 && insert is null && request.Policy == ImportErrorPolicy.Stop)
            {
                // Analysis with "stop": no need to read further to know it cannot apply.
                break;
            }

            if (read % request.BatchSize == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new OperationProgress(insert is null ? "analyze" : "import", read, null, null));
            }
        }

        if (insert is not null && fatal is null && await FlushAsync() is { IsFailure: true } last)
        {
            return last.Error!;
        }

        var summary = new ImportAnalysisDto(
            TargetOf(request.ObjectId), handle.Context.Environment == EnvironmentKind.Production, read, valid, invalidRows, truncated, transactional,
            [.. columns.Where(c => request.Mapping.All(m => m.TargetColumn != c.Name)).Select(c => c.Name)],
            [.. errors.Select(e => new ImportErrorDto(e.Key.Column, e.Key.Code, e.Value.Count, e.Value.Lines))]);
        if (fatal is null && invalidRows > 0)
        {
            fatal = request.Policy == ImportErrorPolicy.Stop
                ? new PassFatal("import.rows_invalid", "Some rows cannot be converted; fix the file or choose to skip them.", errors.Values.First().Lines[0])
                : invalidRows > request.MaxErrors
                    ? new PassFatal("import.too_many_errors", "More rows than allowed cannot be converted.", null)
                    : null;
        }

        return new PassResult(summary, fatal);
    }
}
