using System.Globalization;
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
    private const int MaxFailures = 1_000_000;
    private const string CancelledCode = "import.cancelled";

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
            StatementIntent.Write, new SqlRiskFacts(StatementRisk.None, ObjectNames.Of(request.ObjectId)), handle.Context.Environment, handle.Context.ReadOnly));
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
                return Report(false, summary, 0, transactional, fatal.Code, fatal.Message, null, null);
            }

            if (!confirmed)
            {
                var ticket = confirmationTokens.Issue(request.SessionId, hash);
                var prompt = new ConfirmationRequestDto(
                    ticket.Token, assessment.Target, StatementIntent.Write.ToString(), false,
                    handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
                return Report(false, summary, 0, transactional, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
            }
        }

        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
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
                outcome = await ApplyAsync(handle, request, columns.Value, file, transactional, progress, linked.Token);
            }
            catch (OperationCanceledException)
            {
                outcome = Result<ImportReportDto>.Cancelled();
            }

            if (outcome.IsSuccess)
            {
                outcome = outcome.Value with { FileHash = fileHash };
            }

            var (auditOutcome, errorCode, count) = outcome.IsFailure
                ? (outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Error?.Code, 0L)
                : outcome.Value.Applied
                    ? (AuditOutcome.Succeeded, null, outcome.Value.RowsInserted)
                    : (outcome.Value.ErrorCode == CancelledCode ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Value.ErrorCode, outcome.Value.RowsInserted);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash, (int)Math.Min(count, int.MaxValue),
                auditOutcome, errorCode, "data.import"));
            return outcome;
        }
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
        return TextHash.Sha256(text.ToString());
    }

    private static Result<ImportReportDto> Report(
        bool applied, ImportAnalysisDto analysis, long inserted, bool transactional, string? code, string? message, long? failedLine,
        ConfirmationRequestDto? confirmation) =>
        new ImportReportDto(
            applied, analysis.RowsRead, inserted, analysis.RowsInvalid, transactional, code, message, failedLine,
            analysis, confirmation);

    private async Task<Result<ImportReportDto>> ApplyAsync(
        SessionHandle handle, ImportRequest request, IReadOnlyList<BrowseColumnDto> columns, FileStream file, bool transactional,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (request.Policy == ImportErrorPolicy.Partial)
        {
            return await ApplyPartialAsync(handle, request, columns, file, transactional, progress, cancellationToken);
        }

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
                    await SessionTransactions.RollbackQuietlyAsync(handle.Session);
                }

                return pass.IsCancelled ? Result<ImportReportDto>.Cancelled() : pass.Error!;
            }

            if (pass.Value.Fatal is { } fatal)
            {
                if (transactional)
                {
                    await SessionTransactions.RollbackQuietlyAsync(handle.Session);
                    inserted = 0;
                }

                return Report(false, pass.Value.Summary, inserted, transactional, fatal.Code, fatal.Message, fatal.Line, null);
            }

            if (transactional)
            {
                if (await SessionTransactions.CommitAsync(handle.Session, cancellationToken) is { } refused)
                {
                    return refused.Code == SessionTransactions.CommitUnknown
                        ? refused
                        : Report(false, pass.Value.Summary, 0, true, refused.Code, refused.Message, null, null);
                }
            }

            return Report(true, pass.Value.Summary, inserted, transactional, null, null, null, null);
        }
        catch
        {
            // Also for a file that stops being readable: the session must never be left inside the transaction.
            if (transactional)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }

            throw;
        }
    }

    // Each batch is its own transaction: what went in stays, and the report says which rows did not.
    private async Task<Result<ImportReportDto>> ApplyPartialAsync(
        SessionHandle handle, ImportRequest request, IReadOnlyList<BrowseColumnDto> columns, FileStream file, bool transactional,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var rows = new RowOutcomes();

        ImportReportDto Partial(ImportAnalysisDto analysis, bool applied, string? code, string? message, long? failedLine) =>
            Report(applied, analysis, rows.Inserted.Count, transactional, code, message, failedLine, null).Value
                with
            { Failures = rows.Failures, InsertedLines = rows.Inserted };

        ImportAnalysisDto Unfinished() => new(
            handle.Context.Environment == EnvironmentKind.Production,
            rows.Inserted.Count + rows.Failures.Count, rows.Inserted.Count, rows.Failures.Count, false, transactional, [], []);

        try
        {
            var pass = await RunAsync(handle, request, columns, file, transactional, async (command, line, rowCount) =>
            {
                if (transactional)
                {
                    var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
                    if (begun.IsFailure)
                    {
                        return begun.IsCancelled ? throw new OperationCanceledException(cancellationToken) : new PassFatal(begun.Error!.Code, begun.Error.Message, line);
                    }
                }

                var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
                if (executed.IsFailure || executed.Value.RowsAffected != rowCount)
                {
                    if (transactional)
                    {
                        await SessionTransactions.RollbackQuietlyAsync(handle.Session);
                    }

                    return executed.IsCancelled
                        ? throw new OperationCanceledException(cancellationToken)
                        : executed.IsFailure
                            ? new PassFatal(executed.Error!.Code, executed.Error.Message, line)
                            : new PassFatal("import.row_not_inserted", "The database did not insert exactly the rows sent.", line);
                }

                if (transactional && await SessionTransactions.CommitAsync(handle.Session, cancellationToken) is { } refused)
                {
                    return new PassFatal(refused.Code, refused.Message, line);
                }

                return null;
            }, progress, cancellationToken, rows);

            if (pass.IsFailure)
            {
                return pass.IsCancelled
                    ? Partial(Unfinished(), false, CancelledCode, "The import was cancelled.", null)
                    : rows.Inserted.Count == 0
                        ? pass.Error!
                        : Partial(Unfinished(), false, pass.Error!.Code, pass.Error.Message, null);
            }

            return pass.Value.Fatal is { } fatal
                ? Partial(pass.Value.Summary, false, fatal.Code, fatal.Message, fatal.Line)
                : Partial(pass.Value.Summary, true, null, null, null);
        }
        catch (OperationCanceledException)
        {
            // Given up between the rows of a batch and its commit, the transaction of the batch is still open.
            if (transactional)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }

            return Partial(Unfinished(), false, CancelledCode, "The import was cancelled.", null);
        }
        catch
        {
            // Also for a file that stops being readable: the session must never be left inside a batch.
            if (transactional)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }

            throw;
        }
    }

    // Errors after which the next row cannot do better: the connection is gone or the outcome is unknown.
    private static bool StopsEverything(string code) =>
        code == SessionTransactions.CommitUnknown || code.Contains("connection", StringComparison.Ordinal)
        || code.Contains("session", StringComparison.Ordinal) || code.Contains("timeout", StringComparison.Ordinal);

    private sealed class RowOutcomes
    {
        public List<long> Inserted { get; } = [];

        public List<ImportRowFailureDto> Failures { get; } = [];

        public void Fail(long line, string column, string reason)
        {
            if (Failures.Count < MaxFailures)
            {
                Failures.Add(new ImportRowFailureDto(line, column, reason));
            }
        }
    }

    private sealed record PassFatal(string Code, string Message, long? Line);

    private sealed record PassResult(ImportAnalysisDto Summary, PassFatal? Fatal);

    /// <summary>The rows that cannot be converted, by column and reason, with their first lines.</summary>
    private sealed class RowErrors
    {
        private readonly Dictionary<(string Column, string Code), (long Count, List<long> Lines)> _errors = [];

        public long FirstLine => _errors.Values.First().Lines[0];

        public void Note(string column, string code, long line)
        {
            var (count, lines) = _errors.TryGetValue((column, code), out var known) ? known : (0, []);
            if (lines.Count < MaxLinesPerError)
            {
                lines.Add(line);
            }

            _errors[(column, code)] = (count + 1, lines);
        }

        public IReadOnlyList<ImportErrorDto> ToList() =>
            [.. _errors.Select(e => new ImportErrorDto(e.Key.Column, e.Key.Code, e.Value.Count, e.Value.Lines))];
    }

    /// <summary>
    /// Gathers rows and sends them as one multi-row INSERT (ADR-MDA-022); a failure carries the line of the first row of the batch.
    /// In partial mode (<paramref name="outcomes"/>) a refused batch goes again row by row, to find which rows the database does not accept.
    /// </summary>
    private sealed class InsertBatch(
        int size, Func<IReadOnlyList<IReadOnlyList<object?>>, Result<DatabaseCommand>> build,
        Func<DatabaseCommand, long, int, Task<PassFatal?>> insert, int? timeoutSeconds, RowOutcomes? outcomes)
    {
        private readonly List<long> _lines = new(size);
        private readonly List<IReadOnlyList<object?>> _rows = new(size);

        /// <summary>What ended the pass; null while it can go on.</summary>
        public PassFatal? Fatal { get; private set; }

        public async Task<Result<Unit>> AddAsync(IReadOnlyList<object?> values, long line)
        {
            _rows.Add(values);
            _lines.Add(line);
            return _rows.Count >= size ? await FlushAsync() : Result.Success();
        }

        public async Task<Result<Unit>> FlushAsync()
        {
            if (_rows.Count == 0)
            {
                return Result.Success();
            }

            var rows = _rows.ToArray();
            var lines = _lines.ToArray();
            _rows.Clear();
            _lines.Clear();

            var (error, refused) = await SendAsync(rows, lines[0]);
            if (error is not null)
            {
                return error;
            }

            if (outcomes is null)
            {
                Fatal = refused;
            }
            else if (refused is null)
            {
                outcomes.Inserted.AddRange(lines);
            }
            else if (rows.Length == 1 || StopsEverything(refused.Code))
            {
                Refuse(refused, lines[0]);
            }
            else
            {
                for (var i = 0; i < rows.Length && Fatal is null; i++)
                {
                    (error, refused) = await SendAsync([rows[i]], lines[i]);
                    if (error is not null)
                    {
                        return error;
                    }

                    if (refused is null)
                    {
                        outcomes.Inserted.Add(lines[i]);
                    }
                    else
                    {
                        Refuse(refused, lines[i]);
                    }
                }
            }

            return Result.Success();
        }

        private void Refuse(PassFatal refused, long line)
        {
            if (StopsEverything(refused.Code))
            {
                Fatal = refused;
            }
            else
            {
                outcomes!.Fail(line, string.Empty, refused.Message);
            }
        }

        private async Task<(Error? Built, PassFatal? Refused)> SendAsync(IReadOnlyList<IReadOnlyList<object?>> rows, long line)
        {
            var built = build(rows);
            return built.IsFailure
                ? (built.Error, null)
                : (null, await insert(built.Value with { TimeoutSeconds = timeoutSeconds }, line, rows.Count));
        }
    }

    /// <summary>
    /// Reads the whole file and converts every row. Without <paramref name="insert"/> it is the analysis; with it, every
    /// valid row is built into an INSERT and handed over, and the first fatal answer stops the pass.
    /// </summary>
    private async Task<Result<PassResult>> RunAsync(
        SessionHandle handle, ImportRequest request, IReadOnlyList<BrowseColumnDto> columns, FileStream file, bool transactional,
        Func<DatabaseCommand, long, int, Task<PassFatal?>>? insert, IProgress<OperationProgress>? progress, CancellationToken cancellationToken,
        RowOutcomes? outcomes = null)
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
        var columnNames = mapped.Select(m => m.Column.Name).ToArray();
        // Without transactions a refused batch could have gone in partly, so partial mode sends one row at a time.
        var rowsPerInsert = insert is null || (outcomes is not null && !transactional) ? 1 : handle.Connector.DataEditor.MaxRowsPerInsert(columnNames.Length);
        var batch = insert is null ? null : new InsertBatch(
            rowsPerInsert, rows => handle.Connector.DataEditor.BuildInsertBatch(target, columnNames, rows), insert, limits.DefaultCommandTimeoutSeconds, outcomes);

        var errors = new RowErrors();
        long read = 0, valid = 0, invalidRows = 0;
        var truncated = false;
        while (batch?.Fatal is null)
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
                errors.Note("(row)", status.Value.ErrorCode!, line);
                outcomes?.Fail(line, string.Empty, status.Value.ErrorCode!);
            }
            else
            {
                var values = batch is null ? null : new object?[mapped.Length];
                var rowOk = true;
                for (var i = 0; i < mapped.Length; i++)
                {
                    var (source, column) = mapped[i];
                    var (value, code) = ImportSupport.ConvertValue(column.Kind, column.DataType, reader.Current[source], request.Options.EmptyTextIsNull);
                    if (code is not null)
                    {
                        errors.Note(column.Name, code, line);
                        if (rowOk)
                        {
                            outcomes?.Fail(line, column.Name, code);
                        }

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
                    if (batch is not null && await batch.AddAsync(values!, line) is { IsFailure: true } failed)
                    {
                        return failed.Error!;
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

        if (batch is { Fatal: null } && await batch.FlushAsync() is { IsFailure: true } last)
        {
            return last.Error!;
        }

        var summary = new ImportAnalysisDto(
            handle.Context.Environment == EnvironmentKind.Production, read, valid, invalidRows, truncated, transactional,
            [.. columns.Where(c => request.Mapping.All(m => m.TargetColumn != c.Name)).Select(c => c.Name)],
            errors.ToList());
        var fatal = batch?.Fatal;
        if (fatal is null && invalidRows > 0 && request.Policy != ImportErrorPolicy.Partial)
        {
            fatal = request.Policy == ImportErrorPolicy.Stop
                ? new PassFatal("import.rows_invalid", "Some rows cannot be converted; fix the file or choose to skip them.", errors.FirstLine)
                : invalidRows > request.MaxErrors
                    ? new PassFatal("import.too_many_errors", "More rows than allowed cannot be converted.", null)
                    : null;
        }

        return new PassResult(summary, fatal);
    }
}
