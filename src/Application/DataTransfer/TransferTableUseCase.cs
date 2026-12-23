using System.Diagnostics;
using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.Application.DataBrowsing;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>
/// Copies a table into a table of another open session (RF-MDA-044, ADR-MDA-027). The first call only analyses: it counts the
/// rows of the source, resolves the column mapping and returns the impact summary with a confirmation, writing nothing. The token
/// is tied to the whole request, so a changed mapping or table needs a new analysis. Applying streams the source through
/// <see cref="IStreamingQueryExecutor"/> (one row buffer, never the table) into multi-row INSERTs of at most
/// <see cref="TransferRequest.BatchRows"/> rows on the target, in one transaction when the target has one: a database error, a
/// value that does not fit or a cancellation undoes everything. Nothing goes to the SQL history; the audit trail keeps counts and
/// the hash, never values.
/// </summary>
internal sealed class TransferTableUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits) : ITransferTableUseCase
{
    private const string Operation = "data.transfer";
    private const int ProgressEveryRows = 1_000;

    public async Task<Result<TransferReportDto>> ExecuteAsync(
        TransferRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.SourceObjectId) || string.IsNullOrWhiteSpace(request.TargetObjectId)
            || request.BatchRows is < 1 or > 10_000 || request.MaxRows is <= 0)
        {
            return Error.Validation("transfer.request_invalid", "The transfer request is not valid.");
        }

        if (request.SourceSessionId == request.TargetSessionId)
        {
            return Error.Validation("transfer.same_session", "The source and the target must be two different open connections.");
        }

        if (!sessions.TryGet(new SessionId(request.SourceSessionId), out var source) || !sessions.TryGet(new SessionId(request.TargetSessionId), out var target))
        {
            return ApplicationErrors.SessionNotFound;
        }

        foreach (var handle in new[] { source, target })
        {
            if (!handle.Capabilities.GetState(CapabilityKeys.DataTransfer).IsUsable())
            {
                return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.DataTransfer);
            }
        }

        var transactional = target.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable();
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write, new SqlRiskFacts(StatementRisk.None, TargetOf(request.TargetObjectId)), target.Context.Environment, target.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || target.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, string.Empty, 0,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        var sourceColumns = await BrowseTableDataUseCase.LoadColumnsAsync(source, request.SourceObjectId, null, cancellationToken);
        if (sourceColumns.IsFailure)
        {
            return sourceColumns.IsCancelled ? Result<TransferReportDto>.Cancelled() : sourceColumns.Error!;
        }

        var targetColumns = await BrowseTableDataUseCase.LoadColumnsAsync(target, request.TargetObjectId, null, cancellationToken);
        if (targetColumns.IsFailure)
        {
            return targetColumns.IsCancelled ? Result<TransferReportDto>.Cancelled() : targetColumns.Error!;
        }

        var mapping = ResolveMapping(request.Mapping, sourceColumns.Value, targetColumns.Value);
        if (mapping.IsFailure)
        {
            return mapping.Error!;
        }

        var counted = await CountAsync(source, request.SourceObjectId, classifier, limits, cancellationToken);
        if (counted.IsFailure)
        {
            return counted.IsCancelled ? Result<TransferReportDto>.Cancelled() : counted.Error!;
        }

        var mapped = mapping.Value;
        var analysis = new TransferAnalysisDto(
            TargetOf(request.SourceObjectId),
            TargetOf(request.TargetObjectId),
            counted.Value,
            [.. mapped.Select(m => new TransferColumnMapping(m.Source.Name, m.Target.Name))],
            [.. targetColumns.Value.Where(c => mapped.All(m => m.Target.Name != c.Name)).Select(c => c.Name)],
            [.. sourceColumns.Value.Where(c => mapped.All(m => m.Source.Name != c.Name)).Select(c => c.Name)],
            transactional,
            target.Context.Environment == EnvironmentKind.Production);
        var hash = HashOf(request, analysis.Mapping);

        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.TargetSessionId, hash))
        {
            var ticket = confirmationTokens.Issue(request.TargetSessionId, hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, assessment.Target, StatementIntent.Write.ToString(), false, analysis.Production, ticket.ExpiresAtUtc);
            return new TransferReportDto(
                false, 0, 0, transactional, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, 0, analysis, prompt);
        }

        if (!source.Lifetime.TryBeginOperation(out var sourceOperation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (sourceOperation)
        {
            if (!target.Lifetime.TryBeginOperation(out var targetOperation))
            {
                return ApplicationErrors.SessionNotFound;
            }

            using (targetOperation)
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, source.Lifetime.Closing, target.Lifetime.Closing);
                Result<TransferReportDto> outcome;
                try
                {
                    outcome = await ApplyAsync(source, target, request, targetColumns.Value, mapped, analysis, transactional, progress, linked.Token);
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    outcome = Result<TransferReportDto>.Cancelled();
                }

                var (auditOutcome, errorCode, count) = outcome.IsFailure
                    ? (outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Error?.Code, 0L)
                    : outcome.Value.Applied
                        ? (AuditOutcome.Succeeded, null, outcome.Value.RowsInserted)
                        : (AuditOutcome.Failed, outcome.Value.ErrorCode, outcome.Value.RowsInserted);
                await auditRecorder.RecordAsync(new AuditEntry(
                    target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash, (int)Math.Min(count, int.MaxValue),
                    auditOutcome, errorCode, Operation));
                return outcome;
            }
        }
    }

    private static string TargetOf(string objectId)
    {
        var parts = objectId.Split('/');
        return parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : objectId;
    }

    internal sealed record MappedColumn(BrowseColumnDto Source, BrowseColumnDto Target);

    internal static Result<IReadOnlyList<MappedColumn>> ResolveMapping(
        IReadOnlyList<TransferColumnMapping>? requested, IReadOnlyList<BrowseColumnDto> source, IReadOnlyList<BrowseColumnDto> target)
    {
        var pairs = requested ?? [.. source
            .Select(s => (Source: s, Target: target.FirstOrDefault(t => string.Equals(t.Name, s.Name, StringComparison.OrdinalIgnoreCase))))
            .Where(p => p.Target is not null)
            .Select(p => new TransferColumnMapping(p.Source.Name, p.Target!.Name))];
        if (pairs.Count == 0)
        {
            return Error.Validation("transfer.mapping_invalid", "No column has the same name in the two tables: map the columns.");
        }

        var seenSource = new HashSet<string>(StringComparer.Ordinal);
        var seenTarget = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<MappedColumn>();
        foreach (var pair in pairs)
        {
            var s = source.FirstOrDefault(c => c.Name == pair.SourceColumn);
            var t = target.FirstOrDefault(c => c.Name == pair.TargetColumn);
            if (s is null || t is null || !seenSource.Add(s.Name) || !seenTarget.Add(t.Name))
            {
                return Error.Validation("transfer.mapping_invalid", "The column mapping is not valid.");
            }

            result.Add(new MappedColumn(s, t));
        }

        return result;
    }

    internal static async Task<Result<long>> CountAsync(
        SessionHandle handle, string objectId, IStatementClassifier classifier, QueryExecutionLimits limits, CancellationToken cancellationToken)
    {
        var quoted = handle.Connector.LiteralFormatter.QuoteObject(objectId);
        if (quoted is null)
        {
            return Error.Validation("transfer.object_invalid", "The table is not valid.");
        }

        var command = new DatabaseCommand("SELECT COUNT(*) FROM " + quoted, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, true);
        if (classifier.Classify(handle.Context.ConnectorId.Value, command.Text) != StatementIntent.Read)
        {
            return new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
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
                var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, linked.Token);
                if (run.IsFailure)
                {
                    return run.IsCancelled ? Result<long>.Cancelled() : run.Error!;
                }

                foreach (var set in run.Value.ResultSets)
                {
                    await foreach (var row in set.Rows.WithCancellation(linked.Token))
                    {
                        return row.Count > 0 && row[0] is { } cell
                            ? System.Convert.ToInt64(cell, CultureInfo.InvariantCulture)
                            : 0L;
                    }
                }

                return 0L;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<long>.Cancelled();
            }
        }
    }

    /// <summary>Canonical hash of everything the user confirmed.</summary>
    internal static string HashOf(TransferRequest request, IReadOnlyList<TransferColumnMapping> mapping)
    {
        var text = new StringBuilder();
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        Add(request.SourceSessionId.ToString("N"));
        Add(request.SourceObjectId);
        Add(request.TargetSessionId.ToString("N"));
        Add(request.TargetObjectId);
        foreach (var m in mapping)
        {
            Add(m.SourceColumn);
            Add(m.TargetColumn);
        }

        Add(request.MaxRows?.ToString(CultureInfo.InvariantCulture));
        return TextHash.Sha256(text.ToString());
    }

    private async Task<Result<TransferReportDto>> ApplyAsync(
        SessionHandle source,
        SessionHandle target,
        TransferRequest request,
        IReadOnlyList<BrowseColumnDto> targetColumns,
        IReadOnlyList<MappedColumn> mapped,
        TransferAnalysisDto analysis,
        bool transactional,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var browse = source.Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(
            request.SourceObjectId, [.. mapped.Select(m => new BrowseColumn(m.Source.Name, m.Source.IsPrimaryKey, m.Source.Kind))], [], [], PageSize: 1, AfterKey: null, Offset: 0));
        if (browse.IsFailure)
        {
            return browse.Error!;
        }

        var read = browse.Value with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(source.Context.ConnectorId.Value, read.Text) != StatementIntent.Read)
        {
            return new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        if (transactional)
        {
            var begun = await target.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return begun.IsCancelled ? Result<TransferReportDto>.Cancelled() : begun.Error!;
            }
        }

        var editTarget = new DataEditTarget(request.TargetObjectId, [.. targetColumns.Select(c => c.Name)], []);
        var sink = new TransferSink(target, editTarget, mapped, limits.DefaultCommandTimeoutSeconds, request.BatchRows, request.MaxRows, analysis.SourceRows, progress);
        try
        {
            var streamed = await source.Connector.StreamingExecutor.StreamAsync(source.Session, read, sink, cancellationToken);
            if (streamed.IsFailure && sink.Fatal is null)
            {
                await RollbackAsync(target, transactional);
                if (streamed.IsCancelled)
                {
                    return Result<TransferReportDto>.Cancelled();
                }

                // Without a transaction the rows already written stay, and the report says so.
                return transactional || sink.Inserted == 0
                    ? streamed.Error!
                    : Report(false, sink, sink.Inserted, false, streamed.Error!.Code, streamed.Error.Message, null, analysis, stopwatch);
            }

            if (sink.Fatal is null)
            {
                await sink.FlushAsync(cancellationToken);
            }

            if (sink.Fatal is { } fatal)
            {
                await RollbackAsync(target, transactional);
                return Report(false, sink, transactional ? 0 : sink.Inserted, transactional, fatal.Code, fatal.Message, fatal.Row, analysis, stopwatch);
            }

            if (transactional)
            {
                var committed = await target.Session.CommitAsync(cancellationToken);
                if (committed.IsFailure)
                {
                    await RollbackAsync(target, true);
                    return Report(false, sink, 0, true, committed.Error!.Code, committed.Error.Message, null, analysis, stopwatch);
                }
            }

            progress?.Report(new OperationProgress("completed", sink.Read, analysis.SourceRows, null));
            return Report(true, sink, sink.Inserted, transactional, null, null, null, analysis, stopwatch);
        }
        catch
        {
            // Also for what a driver throws unexpectedly: the session must never be left inside the transaction.
            await RollbackAsync(target, transactional);
            throw;
        }
    }

    internal static async Task RollbackAsync(SessionHandle target, bool transactional)
    {
        if (transactional)
        {
            // The transaction may already be gone (a broken connection); the outcome is reported either way.
            _ = await target.Session.RollbackAsync(CancellationToken.None);
        }
    }

    private static Result<TransferReportDto> Report(
        bool applied, TransferSink sink, long inserted, bool transactional, string? code, string? message, long? failedRow, TransferAnalysisDto analysis, Stopwatch stopwatch) =>
        new TransferReportDto(applied, sink.Read, inserted, transactional, code, message, failedRow, stopwatch.ElapsedMilliseconds, analysis, null);

    internal sealed record SinkFatal(string Code, string Message, long? Row, bool ConnectionLost = false);

    /// <summary>Receives the rows of the source, converts them to the target's types and writes them in batches.</summary>
    internal sealed class TransferSink(
        SessionHandle target,
        DataEditTarget editTarget,
        IReadOnlyList<MappedColumn> mapped,
        int timeoutSeconds,
        int batchRows,
        long? maxRows,
        long totalRows,
        IProgress<OperationProgress>? progress) : IRowSink
    {
        private readonly string[] _targetNames = [.. mapped.Select(m => m.Target.Name)];
        private readonly List<IReadOnlyList<object?>> _batch = [];
        private readonly int _rowsPerInsert = Math.Max(1, Math.Min(batchRows, target.Connector.DataEditor.MaxRowsPerInsert(mapped.Count)));
        private long _batchFirstRow;

        public SinkFatal? Fatal { get; private set; }

        public long Read { get; private set; }

        public long Inserted { get; private set; }

        /// <summary>MySQL zero dates (0000-00-00) written as NULL.</summary>
        public long ZeroDates { get; private set; }

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken)
        {
            if (columns.Count != mapped.Count)
            {
                Fatal = new SinkFatal("transfer.columns_mismatch", "The source returned other columns than the mapping.", null);
            }

            return ValueTask.CompletedTask;
        }

        public async ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            if (Fatal is not null || (maxRows is { } max && Read >= max))
            {
                return false;
            }

            Read++;
            var values = new object?[mapped.Count];
            for (var i = 0; i < values.Length; i++)
            {
                var (value, code) = TransferValues.Convert(row[i], mapped[i].Target.Kind);
                if (code is not null)
                {
                    Fatal = new SinkFatal(code, "A value does not fit the type of its target column; nothing was kept.", Read);
                    return false;
                }

                values[i] = value;
                if (value is null && row[i] is string text && TransferValues.IsZeroDate(text))
                {
                    ZeroDates++;
                }
            }

            if (_batch.Count == 0)
            {
                _batchFirstRow = Read;
            }

            _batch.Add(values);
            if (_batch.Count >= _rowsPerInsert)
            {
                await FlushAsync(cancellationToken);
            }

            if (Read % ProgressEveryRows == 0)
            {
                progress?.Report(new OperationProgress("transfer", Read, totalRows, null));
            }

            return Fatal is null;
        }

        /// <summary>Writes the rows gathered so far as one multi-row INSERT (ADR-MDA-022).</summary>
        public async ValueTask FlushAsync(CancellationToken cancellationToken)
        {
            if (_batch.Count == 0 || Fatal is not null)
            {
                return;
            }

            var count = _batch.Count;
            var built = target.Connector.DataEditor.BuildInsertBatch(editTarget, _targetNames, _batch);
            _batch.Clear();
            if (built.IsFailure)
            {
                Fatal = new SinkFatal(built.Error!.Code, built.Error.Message, _batchFirstRow);
                return;
            }

            var executed = await target.Connector.QueryExecutor.ExecuteAsync(target.Session, built.Value with { TimeoutSeconds = timeoutSeconds }, null, cancellationToken);
            if (executed.IsCancelled)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (executed.IsFailure)
            {
                Fatal = new SinkFatal(executed.Error!.Code, executed.Error.Message, _batchFirstRow, ConnectionLoss.Is(executed.Error));
                return;
            }

            if (executed.Value.RowsAffected != count)
            {
                Fatal = new SinkFatal("transfer.row_not_inserted", "The database did not insert exactly the rows sent.", _batchFirstRow);
                return;
            }

            Inserted += count;
        }
    }
}
