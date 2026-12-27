using System.Diagnostics;
using System.Globalization;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Comparison;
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
/// the hash, never values. A target that already has rows takes only the new keys (default), is emptied inside the same
/// transaction after its own destructive confirmation, or receives every row (ADR-MDA-082).
/// </summary>
internal sealed class TransferTableUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    IRowComparer comparer) : ITransferTableUseCase
{
    private const string Operation = "data.transfer";
    private const string ReplaceOperation = "data.transfer.replace";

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

        // Two sessions of one database may copy between its tables, never a table onto itself.
        if (TableCopy.SameDatabase(source.Context, target.Context) && request.SourceObjectId == request.TargetObjectId)
        {
            return Error.Validation("transfer.same_table", "The source and the target are the same table.");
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

        var mapping = TableCopy.ResolveMapping(request.Mapping, sourceColumns.Value, targetColumns.Value);
        if (mapping.IsFailure)
        {
            return mapping.Error!;
        }

        var counted = await TableCopy.CountAsync(source, request.SourceObjectId, classifier, limits, cancellationToken);
        if (counted.IsFailure)
        {
            return counted.IsCancelled ? Result<TransferReportDto>.Cancelled() : counted.Error!;
        }

        var there = await TableCopy.CountAsync(target, request.TargetObjectId, classifier, limits, cancellationToken);
        if (there.IsFailure)
        {
            return there.IsCancelled ? Result<TransferReportDto>.Cancelled() : there.Error!;
        }

        var mapped = mapping.Value;
        var key = KeyOf(targetColumns.Value, mapped, source.Context.ConnectorId.Value, target.Context.ConnectorId.Value);
        var mode = there.Value == 0 ? TransferExistingRows.AppendAll : request.ExistingRows;
        var analysis = new TransferAnalysisDto(
            TargetOf(request.SourceObjectId),
            TargetOf(request.TargetObjectId),
            counted.Value,
            [.. mapped.Select(m => new TransferColumnMapping(m.Source.Name, m.Target.Name))],
            [.. targetColumns.Value.Where(c => mapped.All(m => m.Target.Name != c.Name)).Select(c => c.Name)],
            [.. sourceColumns.Value.Where(c => mapped.All(m => m.Source.Name != c.Name)).Select(c => c.Name)],
            transactional,
            target.Context.Environment == EnvironmentKind.Production)
        {
            TargetRows = there.Value,
            KeyColumns = [.. key.Select(k => k.Target.Name)],
            EffectiveMode = mode,
        };

        if (mode == TransferExistingRows.SkipExisting)
        {
            if (key.Count == 0)
            {
                return Refused("transfer.skip_needs_key", "The target has no key that says which rows are already there.", analysis);
            }

            if (there.Value > DataCompareLimits.MaxRows)
            {
                return Refused("transfer.target_too_large", "The target has too many rows to check their keys.", analysis);
            }
        }

        if (mode == TransferExistingRows.Replace)
        {
            if (!transactional)
            {
                return Refused("transfer.replace_needs_transaction", "The target has no transaction: it is not emptied.", analysis);
            }

            var referenced = await ReferencedAsync(target, request.TargetObjectId, cancellationToken);
            if (referenced is { } error)
            {
                return error.Code == Error.Cancelled.Code ? Result<TransferReportDto>.Cancelled() : error;
            }

            assessment = riskEvaluator.Evaluate(new RiskRequest(
                StatementIntent.Write, new SqlRiskFacts(StatementRisk.Destructive, TargetOf(request.TargetObjectId)), target.Context.Environment, target.Context.ReadOnly));
        }

        var replacing = mode == TransferExistingRows.Replace;
        var operationName = replacing ? ReplaceOperation : Operation;
        var hash = HashOf(request, analysis.Mapping, mode, replacing ? there.Value : null);

        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.TargetSessionId, hash))
        {
            var ticket = confirmationTokens.Issue(request.TargetSessionId, hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, assessment.Target, StatementIntent.Write.ToString(), replacing, analysis.Production, ticket.ExpiresAtUtc);
            return new TransferReportDto(
                false, 0, 0, transactional, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, 0, analysis, prompt);
        }

        if (target.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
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
                    auditOutcome, errorCode, operationName));
                return outcome;
            }
        }
    }

    private static string TargetOf(string objectId)
    {
        var parts = objectId.Split('/');
        return parts.Length > 1 ? string.Join('.', parts[1..].Select(Uri.UnescapeDataString)) : objectId;
    }

    private static TransferReportDto Refused(string code, string message, TransferAnalysisDto analysis) =>
        new(false, 0, 0, analysis.Transactional, code, message, null, 0, analysis, null);

    // The row key of the target (ADR-MDA-021), only when every column of it is copied and its values compare safely.
    private List<MappedColumn> KeyOf(IReadOnlyList<BrowseColumnDto> targetColumns, IReadOnlyList<MappedColumn> mapped, string from, string to)
    {
        var key = new List<MappedColumn>();
        foreach (var column in targetColumns.Where(c => c.IsPrimaryKey))
        {
            var pair = mapped.FirstOrDefault(m => m.Target.Name == column.Name);
            if (pair is null || !comparer.IsComparable(RuleOf(pair), from, to))
            {
                return [];
            }

            key.Add(pair);
        }

        return key;
    }

    private static RowColumnRule RuleOf(MappedColumn m) => new(m.Source.Kind, m.Target.Kind, m.Source.DataType, m.Target.DataType, true);

    // Why the target may not be emptied: another table points at it, or that cannot be checked.
    private static async Task<Error?> ReferencedAsync(SessionHandle target, string objectId, CancellationToken cancellationToken)
    {
        if (!target.Capabilities.GetState(CapabilityKeys.SchemaRead).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.SchemaRead);
        }

        if (!target.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (operation)
        {
            var schema = await target.Connector.SchemaReader.ReadAsync(target.Session, null, cancellationToken);
            if (schema.IsFailure)
            {
                return schema.IsCancelled ? Error.Cancelled : schema.Error;
            }

            var name = Uri.UnescapeDataString(objectId.Split('/')[^1]);
            var emptied = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
            return TableCopy.ReferencedBy(schema.Value, emptied, t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is { } outside
                ? Error.Validation("transfer.target_referenced", outside.Name)
                : null;
        }
    }

    /// <summary>Canonical hash of everything the user confirmed.</summary>
    internal static string HashOf(
        TransferRequest request, IReadOnlyList<TransferColumnMapping> mapping, TransferExistingRows mode, long? rowsToDelete)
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
        Add(mode.ToString());
        Add(rowsToDelete?.ToString(CultureInfo.InvariantCulture));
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
        TransferSink sink;
        long deleted = 0;
        try
        {
            ExistingKeys? existing = null;
            if (analysis.EffectiveMode == TransferExistingRows.SkipExisting)
            {
                progress?.Report(new OperationProgress("keys", 0, analysis.TargetRows, null));
                var keys = await ReadKeysAsync(source, target, request.TargetObjectId, mapped, analysis, cancellationToken);
                if (keys.IsFailure)
                {
                    await TableCopy.RollbackAsync(target, transactional);
                    return keys.IsCancelled ? Result<TransferReportDto>.Cancelled() : keys.Error!;
                }

                existing = keys.Value;
            }
            else if (analysis.EffectiveMode == TransferExistingRows.Replace)
            {
                progress?.Report(new OperationProgress("emptying", 0, analysis.TargetRows, null));
                if (await TableCopy.EmptyAsync(target, request.TargetObjectId, limits, cancellationToken) is { } notEmptied)
                {
                    await TableCopy.RollbackAsync(target, transactional);
                    return notEmptied.Code == Error.Cancelled.Code ? Result<TransferReportDto>.Cancelled() : notEmptied;
                }

                deleted = analysis.TargetRows;
            }

            sink = new TransferSink(
                target, editTarget, mapped, limits.DefaultCommandTimeoutSeconds, request.BatchRows, request.MaxRows, analysis.SourceRows, progress, existing);
            var streamed = await source.Connector.StreamingExecutor.StreamAsync(source.Session, read, sink, cancellationToken);
            if (streamed.IsFailure && sink.Fatal is null)
            {
                await TableCopy.RollbackAsync(target, transactional);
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
                await TableCopy.RollbackAsync(target, transactional);
                // A key or a reference the target refused is said in words of the user, with the database message after.
                var refusedRow = fatal.Category == ErrorCategory.Constraint ? "transfer.target_rejected_row" : fatal.Code;
                return Report(false, sink, transactional ? 0 : sink.Inserted, transactional, refusedRow, fatal.Message, fatal.Row, analysis, stopwatch);
            }

            if (transactional)
            {
                if (await SessionTransactions.CommitAsync(target.Session, cancellationToken) is { } refused)
                {
                    return refused.Code == SessionTransactions.CommitUnknown
                        ? refused
                        : Report(false, sink, 0, true, refused.Code, refused.Message, null, analysis, stopwatch);
                }
            }

            progress?.Report(new OperationProgress("completed", sink.Read, analysis.SourceRows, null));
            return Result<TransferReportDto>.Success(
                Report(true, sink, sink.Inserted, transactional, null, null, null, analysis, stopwatch).Value with { RowsDeleted = deleted });
        }
        catch
        {
            // Also for what a driver throws unexpectedly: the session must never be left inside the transaction.
            await TableCopy.RollbackAsync(target, transactional);
            throw;
        }
    }

    private static Result<TransferReportDto> Report(
        bool applied, TransferSink sink, long inserted, bool transactional, string? code, string? message, long? failedRow, TransferAnalysisDto analysis, Stopwatch stopwatch) =>
        new TransferReportDto(applied, sink.Read, inserted, transactional, code, message, failedRow, stopwatch.ElapsedMilliseconds, analysis, null)
        {
            RowsSkipped = sink.Skipped,
        };

    // Reads only the key columns of the target and keeps their hashes: 16 bytes each, never the values.
    private async Task<Result<ExistingKeys>> ReadKeysAsync(
        SessionHandle source,
        SessionHandle target,
        string targetObjectId,
        IReadOnlyList<MappedColumn> mapped,
        TransferAnalysisDto analysis,
        CancellationToken cancellationToken)
    {
        var key = analysis.KeyColumns.Select(name => mapped.First(m => m.Target.Name == name)).ToList();
        var command = target.Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(
            targetObjectId, [.. key.Select(m => new BrowseColumn(m.Target.Name, true, m.Target.Kind))], [], [], PageSize: 1, AfterKey: null, Offset: 0));
        if (command.IsFailure)
        {
            return command.Error!;
        }

        var read = command.Value with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(target.Context.ConnectorId.Value, read.Text) != StatementIntent.Read)
        {
            return new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider);
        }

        var comparison = comparer.Create(
            [.. key.Select(RuleOf)], source.Context.ConnectorId.Value, target.Context.ConnectorId.Value, new DataCompareOptions(), 0);
        var sink = new KeySink(comparison, (int)analysis.TargetRows);
        var streamed = await target.Connector.StreamingExecutor.StreamAsync(target.Session, read, sink, cancellationToken);
        if (streamed.IsFailure && !sink.Failed)
        {
            return streamed.IsCancelled ? Result<ExistingKeys>.Cancelled() : streamed.Error!;
        }

        return sink.Failed
            ? new Error("transfer.key_not_comparable", "A key value of the target cannot be compared.", ErrorCategory.Validation)
            : new ExistingKeys(comparison, [.. key.Select(k => mapped.ToList().IndexOf(k))], sink.Keys);
    }

    private sealed class KeySink(IRowComparison comparison, int capacity) : IRowSink
    {
        public HashSet<UInt128> Keys { get; } = new(capacity);

        public bool Failed { get; private set; }

        public ValueTask BeginAsync(IReadOnlyList<ColumnDefinition> columns, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<bool> WriteRowAsync(object?[] row, CancellationToken cancellationToken)
        {
            Failed = !comparison.TryHash(row, fromSource: false, out var hashes, out _);
            if (!Failed)
            {
                Keys.Add(hashes.Key);
            }

            return ValueTask.FromResult(!Failed);
        }
    }
}
