using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.Contracts.Schema;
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
/// Copies the rows of every table of a database into the same tables of another connection (RF-MDA-044, ADR-MDA-064). The
/// structure must already be there (the Compare page creates it). Only target tables without rows are filled and the others
/// are named in the report, unless the request asks to replace the data of the target: then they are emptied first. Tables go in the order of the target's foreign keys, all in one transaction: a failure or a cancellation
/// leaves the target as it was. The first call only analyses and returns the confirmation.
/// </summary>
internal sealed class CopyDatabaseUseCase(
    ISessionManager sessions,
    IListTablesUseCase listTables,
    ISchemaPlanner planner,
    IStatementClassifier classifier,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider,
    ILogger<CopyDatabaseUseCase> logger) : ICopyDatabaseUseCase
{
    private const string Operation = "data.transfer";
    private const int BatchRows = 500;
    private const string TargetNotEmpty = "copy.target_not_empty";
    private const string CommitUnknown = "copy.commit_unknown";

    /// <summary>Message of the progress reported while the two databases are analysed.</summary>
    internal const string AnalysisMessage = "analyze";

    private static readonly Action<ILogger, string, int, int, long, Exception?> StepLog = LoggerMessage.Define<string, int, int, long>(
        LogLevel.Information, new EventId(1, "CopyAnalysis"), "Copy analysis: {Step} ({Done}/{Total}) at {Elapsed} ms");

    private static readonly Action<ILogger, string, long, long, long, bool, Exception?> TableLog = LoggerMessage.Define<string, long, long, long, bool>(
        LogLevel.Information, new EventId(2, "CopyTable"), "Copy table {Table}: source {Source}, target before {Target}, copied {Copied}, skipped {Skipped}");

    private static readonly Action<ILogger, string, Exception?> EndLog = LoggerMessage.Define<string>(
        LogLevel.Information, new EventId(3, "CopyEnd"), "Copy ended: {Outcome}");

    private static readonly Action<ILogger, string, Exception?> ReconnectLog = LoggerMessage.Define<string>(
        LogLevel.Information, new EventId(5, "CopyReconnect"), "Copy lost a connection while {Stage}; trying once more on a new one");

    private static readonly Action<ILogger, string, Exception?> UnexpectedLog = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(4, "CopyUnexpected"), "Copy failed with an unexpected {ExceptionType}");

    // A driver may put the value it could not read in the message of its exception: the log only gets the type.
    private Error Unexpected(Exception exception)
    {
        UnexpectedLog(logger, exception.GetType().FullName ?? exception.GetType().Name, null);
        return new Error("copy.unexpected", exception.Message, ErrorCategory.Provider);
    }

    private static string OutcomeOf(Result<CopyDatabaseReportDto> result) =>
        result.IsCancelled ? Error.Cancelled.Code
        : result.IsFailure ? result.Error!.Code
        : result.Value.Applied ? "applied"
        : (result.Value.ErrorCode ?? "not applied") + (result.Value.FailedTable is { } table ? " in table " + table : string.Empty);

    private void LogTables(IReadOnlyList<CopyTableSummary> tables)
    {
        foreach (var t in tables)
        {
            TableLog(logger, t.Table, t.SourceRows, t.TargetRows, t.RowsCopied, t.Skipped, null);
        }
    }

    private static void LogStep(ILogger logger, string step, int done, int total, long elapsed) => StepLog(logger, step, done, total, elapsed, null);

    private sealed record Job(
        string Name,
        string SourceId,
        string TargetId,
        IReadOnlyList<TransferTableUseCase.MappedColumn> Columns,
        IReadOnlyList<string> TargetColumns,
        string? IdentityColumn,
        long Rows,
        long TargetRows);

    private sealed record Plan(IReadOnlyList<Job> Jobs, IReadOnlyList<CopyTableSummary> Skipped);

    public async Task<Result<CopyDatabaseReportDto>> ExecuteAsync(
        CopyDatabaseRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Result<CopyDatabaseReportDto> result;
        try
        {
            result = await RunCopyAsync(request, progress, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = Result<CopyDatabaseReportDto>.Cancelled();
        }
#pragma warning disable CA1031 // Whatever a driver throws is a failed copy, which the user and the log must see.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            result = Unexpected(ex);
        }

        // Every call ends here, so the log always says how: the analysis that asks for a confirmation too.
        EndLog(logger, OutcomeOf(result), null);
        return result;
    }

    private async Task<Result<CopyDatabaseReportDto>> RunCopyAsync(
        CopyDatabaseRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        // The confirmation is as old as it was when it arrived: counting the tables again may take longer than its lifetime.
        var presentedAt = timeProvider.GetUtcNow();
        if (request.SourceSessionId == request.TargetSessionId)
        {
            return Error.Validation("transfer.same_session", "The source and the target must be two different open connections.");
        }

        if (!sessions.TryGet(new SessionId(request.SourceSessionId), out var source) || !sessions.TryGet(new SessionId(request.TargetSessionId), out var target))
        {
            return ApplicationErrors.SessionNotFound;
        }

        // Two sessions of the same connection are the same database: emptying the target would empty the source.
        if (source.Context.ConnectionId == target.Context.ConnectionId)
        {
            return Error.Validation("transfer.same_session", "The source and the target must be two different open connections.");
        }

        foreach (var handle in new[] { source, target })
        {
            foreach (var capability in new[] { CapabilityKeys.DataTransfer, CapabilityKeys.SchemaRead })
            {
                if (!handle.Capabilities.GetState(capability).IsUsable())
                {
                    return ApplicationErrors.CapabilityUnsupported(capability);
                }
            }
        }

        if (!target.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.Transactions);
        }

        var database = target.Context.DatabaseOrCatalog ?? target.Context.ConnectorId.Value;
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write, new SqlRiskFacts(StatementRisk.None, database), target.Context.Environment, target.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || target.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, string.Empty, 0,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
            return ApplicationErrors.ReadOnlyViolation;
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
                try
                {
                    var planned = await PlanAsync(request, source, target, progress, linked.Token);
                    if (planned is { IsFailure: true, IsCancelled: false } && ConnectionLoss.Is(planned.Error!))
                    {
                        // The analysis only reads, so it can start again; the sessions open their connections by themselves.
                        ReconnectLog(logger, "analysing", null);
                        planned = await PlanAsync(request, source, target, progress, linked.Token);
                    }

                    if (planned.IsFailure)
                    {
                        return planned.IsCancelled ? Result<CopyDatabaseReportDto>.Cancelled() : planned.Error!;
                    }

                    var (jobs, skipped) = planned.Value;

                    // Emptying a table that has rows destroys data, whatever comes after.
                    var risk = jobs.Any(j => j.TargetRows > 0) ? StatementRisk.Destructive : StatementRisk.None;
                    assessment = riskEvaluator.Evaluate(new RiskRequest(
                        StatementIntent.Write, new SqlRiskFacts(risk, database), target.Context.Environment, target.Context.ReadOnly));
                    var rows = jobs.Sum(j => j.Rows);
                    var written = new Dictionary<string, long>(StringComparer.Ordinal);
                    IReadOnlyList<CopyTableSummary> Details(bool applied) =>
                    [
                        .. jobs.Select(x => new CopyTableSummary(x.Name, x.Rows, x.TargetRows, applied ? written.GetValueOrDefault(x.TargetId) : 0, false)),
                        .. skipped,
                    ];

                    if (jobs.Count == 0)
                    {
                        LogTables(Details(false));
                        return new CopyDatabaseReportDto(
                            false, 0, 0, 0, 0, TargetNotEmpty,
                            $"The target tables already have rows ({string.Join(", ", skipped.Select(s => s.Table))}); the copy only fills empty tables.", null, null)
                        { Details = Details(false) };
                    }

                    var hash = HashOf(request, jobs);
                    if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.TargetSessionId, hash, presentedAt))
                    {
                        var ticket = confirmationTokens.Issue(request.TargetSessionId, hash);
                        var prompt = new ConfirmationRequestDto(
                            ticket.Token, database, StatementIntent.Write.ToString(), risk == StatementRisk.Destructive,
                            target.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
                        return new CopyDatabaseReportDto(
                            false, jobs.Count, rows, 0, 0, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt)
                        { Details = Details(false) };
                    }

                    Result<CopyDatabaseReportDto> outcome;
                    try
                    {
                        (outcome, var lost) = await ApplyAsync(source, target, jobs, written, progress, linked.Token);
                        if (lost && !linked.IsCancellationRequested)
                        {
                            // Commit was never sent, so the server undoes what was written. The tables are counted again and the
                            // copy only runs once more when they are exactly what the user confirmed.
                            ReconnectLog(logger, "copying", null);
                            var again = await PlanAsync(request, source, target, progress, linked.Token);
                            if (again.IsSuccess && HashOf(request, again.Value.Jobs) == hash)
                            {
                                (outcome, _) = await ApplyAsync(source, target, again.Value.Jobs, written, progress, linked.Token);
                            }
                        }
                    }
                    catch (OperationCanceledException) when (linked.IsCancellationRequested)
                    {
                        outcome = Result<CopyDatabaseReportDto>.Cancelled();
                    }
#pragma warning disable CA1031 // The transaction is already undone; the failure still goes to the audit trail.
                    catch (Exception ex)
#pragma warning restore CA1031
                    {
                        outcome = Unexpected(ex);
                    }

                    await auditRecorder.RecordAsync(new AuditEntry(
                        target.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash,
                        (int)Math.Min(outcome.IsSuccess ? outcome.Value.RowsCopied : 0, int.MaxValue),
                        outcome.IsSuccess && outcome.Value.Applied ? AuditOutcome.Succeeded : outcome.IsCancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed,
                        outcome.IsFailure ? outcome.Error?.Code : outcome.Value.ErrorCode, Operation));
                    var details = Details(outcome.IsSuccess && outcome.Value.Applied);
                    LogTables(details);
                    return outcome.IsSuccess ? outcome.Value with { Details = details } : outcome;
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    return Result<CopyDatabaseReportDto>.Cancelled();
                }
            }
        }
    }

    // Matches the tables of the two databases, in the order the target's foreign keys ask; a target table with rows is left out.
    private async Task<Result<Plan>> PlanAsync(
        CopyDatabaseRequest request, SessionHandle source, SessionHandle target, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        void Step(string step, int done, int total)
        {
            progress?.Report(new OperationProgress(step, done, total, AnalysisMessage));
            LogStep(logger, step, done, total, clock.ElapsedMilliseconds);
        }

        Step("source structure", 0, 0);
        var from = await source.Connector.SchemaReader.ReadAsync(source.Session, null, cancellationToken);
        if (from.IsFailure)
        {
            return from.IsCancelled ? Result<Plan>.Cancelled() : from.Error!;
        }

        Step("target structure", 0, 0);
        var to = await target.Connector.SchemaReader.ReadAsync(target.Session, null, cancellationToken);
        if (to.IsFailure)
        {
            return to.IsCancelled ? Result<Plan>.Cancelled() : to.Error!;
        }

        if (from.Value.Tables.Count == 0)
        {
            return Error.Validation("copy.nothing_to_copy", "The source database has no tables.");
        }

        var pairs = new Dictionary<SchemaTable, SchemaTable>();
        foreach (var table in from.Value.Tables)
        {
            var match = Find(to.Value.Tables, table.Name, t => t.Name);
            if (match is null || !pairs.TryAdd(match, table))
            {
                return Error.Validation("copy.table_missing", $"The table {table.Name} has no single match in the target; create the structure first.");
            }
        }

        Step("table lists", 0, 0);
        var sourceRefs = await listTables.ExecuteAsync(request.SourceSessionId, cancellationToken);
        if (sourceRefs.IsFailure)
        {
            return sourceRefs.IsCancelled ? Result<Plan>.Cancelled() : sourceRefs.Error!;
        }

        var targetRefs = await listTables.ExecuteAsync(request.TargetSessionId, cancellationToken);
        if (targetRefs.IsFailure)
        {
            return targetRefs.IsCancelled ? Result<Plan>.Cancelled() : targetRefs.Error!;
        }

        var jobs = new List<Job>();
        var skipped = new List<CopyTableSummary>();
        foreach (var change in planner.PlanCreate(to.Value).Changes.OfType<CreateTableChange>())
        {
            if (!pairs.TryGetValue(change.Table, out var origin))
            {
                continue;
            }

            if (change.DeferredForeignKeys.Count > 0)
            {
                return Error.Validation("copy.foreign_key_cycle", $"The foreign keys of {change.Table.Name} form a cycle; the data cannot be copied in order.");
            }

            Step(change.Table.Name, jobs.Count + skipped.Count + 1, pairs.Count);
            var sourceId = IdOf(sourceRefs.Value, origin, from.Value.DatabaseName);
            var targetId = IdOf(targetRefs.Value, change.Table, to.Value.DatabaseName);
            if (sourceId is null || targetId is null)
            {
                return Error.Validation("copy.table_not_found", $"The table {origin.Name} could not be located.");
            }

            var existing = await TransferTableUseCase.CountAsync(target, targetId, classifier, limits, cancellationToken);
            if (existing.IsFailure)
            {
                return existing.IsCancelled ? Result<Plan>.Cancelled() : existing.Error!;
            }

            var counted = await TransferTableUseCase.CountAsync(source, sourceId, classifier, limits, cancellationToken);
            if (counted.IsFailure)
            {
                return counted.IsCancelled ? Result<Plan>.Cancelled() : counted.Error!;
            }

            if (existing.Value > 0 && !request.ReplaceTarget)
            {
                skipped.Add(new CopyTableSummary(change.Table.Name, counted.Value, existing.Value, 0, true));
                continue;
            }

            var sourceColumns = await BrowseTableDataUseCase.LoadColumnsAsync(source, sourceId, null, cancellationToken);
            if (sourceColumns.IsFailure)
            {
                return sourceColumns.IsCancelled ? Result<Plan>.Cancelled() : sourceColumns.Error!;
            }

            var targetColumns = await BrowseTableDataUseCase.LoadColumnsAsync(target, targetId, null, cancellationToken);
            if (targetColumns.IsFailure)
            {
                return targetColumns.IsCancelled ? Result<Plan>.Cancelled() : targetColumns.Error!;
            }

            var mapping = TransferTableUseCase.ResolveMapping(null, sourceColumns.Value, targetColumns.Value);
            if (mapping.IsFailure || mapping.Value.Count != sourceColumns.Value.Count)
            {
                return Error.Validation("copy.columns_missing", $"The target table {change.Table.Name} does not have all the columns of the source.");
            }

            var identity = change.Table.Columns.FirstOrDefault(c => c.IsIdentity)?.Name;
            jobs.Add(new Job(
                change.Table.Name, sourceId, targetId, mapping.Value, [.. targetColumns.Value.Select(c => c.Name)],
                identity is not null && mapping.Value.Any(m => m.Target.Name == identity) ? identity : null, counted.Value, existing.Value));
        }

        // A table outside the copy that points at an emptied one could lose its rows with them (ON DELETE CASCADE) or block it.
        var emptied = jobs.Where(x => x.TargetRows > 0).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (emptied.Count > 0
            && to.Value.Tables.FirstOrDefault(x => !pairs.ContainsKey(x) && x.ForeignKeys.Any(k => emptied.Contains(k.ReferencedTable))) is { } outside)
        {
            return Error.Validation(
                "copy.referenced_by_other_table", $"The table {outside.Name}, which is only in the target, refers to data that would be replaced; nothing was changed.");
        }

        return new Plan(jobs, skipped);
    }

    private static T? Find<T>(IReadOnlyList<T> items, string name, Func<T, string> nameOf)
        where T : class
    {
        var exact = items.Where(i => string.Equals(nameOf(i), name, StringComparison.Ordinal)).ToList();
        if (exact.Count == 0)
        {
            exact = [.. items.Where(i => string.Equals(nameOf(i), name, StringComparison.OrdinalIgnoreCase))];
        }

        return exact.Count == 1 ? exact[0] : null;
    }

    // Where the dialect has no schemas the tree still shows the database (MySQL) or "main" (SQLite) above the table.
    private static string? IdOf(IReadOnlyList<TableRefDto> refs, SchemaTable table, string? database)
    {
        var named = refs.Where(r => string.Equals(r.Name, table.Name, StringComparison.Ordinal)).ToList();
        var schema = table.Schema ?? database;
        var found = named.Where(r => string.Equals(r.Schema, schema, StringComparison.Ordinal)).ToList();
        if (found.Count == 0 && table.Schema is null)
        {
            found = [.. named.Where(r => r.Schema is null or "main")];
        }

        return found.Count == 1 ? found[0].ObjectId : null;
    }

    private static string HashOf(CopyDatabaseRequest request, IReadOnlyList<Job> jobs)
    {
        var text = new StringBuilder(request.ReplaceTarget ? "replace|" : "copy|");
        void Add(string value) => text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
        Add(request.SourceSessionId.ToString("N"));
        Add(request.TargetSessionId.ToString("N"));
        foreach (var job in jobs)
        {
            Add(job.SourceId);
            Add(job.TargetId);
            Add(job.Rows.ToString(CultureInfo.InvariantCulture));
            Add(job.TargetRows.ToString(CultureInfo.InvariantCulture));
        }

        return TextHash.Sha256(text.ToString());
    }

    // "Lost" says that a connection dropped before the commit was sent: nothing of the copy stays in the target.
    private async Task<(Result<CopyDatabaseReportDto> Outcome, bool Lost)> ApplyAsync(
        SessionHandle source,
        SessionHandle target,
        IReadOnlyList<Job> jobs,
        Dictionary<string, long> writtenRows,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var total = jobs.Sum(j => j.Rows);

        // One snapshot of the source, where it costs the writers nothing, so the foreign keys stay consistent.
        var snapshot = false;
        if (source.Connector.SnapshotIsolationLevel is { } level)
        {
            snapshot = (await source.Session.BeginTransactionAsync(new TransactionOptions(level, true), cancellationToken)).IsSuccess;
        }

        var begun = await target.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
        if (begun.IsFailure)
        {
            await TransferTableUseCase.RollbackAsync(source, snapshot);
            return begun.IsCancelled ? (Result<CopyDatabaseReportDto>.Cancelled(), false) : (begun.Error!, ConnectionLoss.Is(begun.Error!));
        }

        var ended = false;
        long copied = 0;
        long zeroDates = 0;
        try
        {
            // Children first, so that no foreign key refuses; all inside the transaction that brings the new rows.
            foreach (var job in jobs.Reverse().Where(j => j.TargetRows > 0))
            {
                var quoted = target.Connector.LiteralFormatter.QuoteObject(job.TargetId);
                var failure = quoted is null
                    ? new Error("transfer.object_invalid", "The table is not valid.", ErrorCategory.Validation)
                    : await RunAsync(target, new DatabaseCommand("DELETE FROM " + quoted, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false), cancellationToken);
                if (failure is not null)
                {
                    return failure.Code == Error.Cancelled.Code
                        ? (Result<CopyDatabaseReportDto>.Cancelled(), false)
                        : (new CopyDatabaseReportDto(false, jobs.Count, total, 0, 0, failure.Code, failure.Message, job.Name, null), ConnectionLoss.Is(failure));
                }
            }

            foreach (var job in jobs)
            {
                progress?.Report(new OperationProgress(job.Name, copied, total, null));
                var written = await CopyTableAsync(source, target, job, progress, cancellationToken);
                if (written.Failure is { } failure)
                {
                    if (failure.Code == Error.Cancelled.Code)
                    {
                        return (Result<CopyDatabaseReportDto>.Cancelled(), false);
                    }

                    return (new CopyDatabaseReportDto(false, jobs.Count, total, 0, 0, failure.Code, failure.Message, job.Name, null), ConnectionLoss.Is(failure));
                }

                writtenRows[job.TargetId] = written.Rows;
                copied += written.Rows;
                zeroDates += written.ZeroDates;
            }

            var refused = await SessionTransactions.CommitAsync(target.Session, cancellationToken);
            ended = true;
            if (refused is not null)
            {
                // Lost while it ran, nobody knows how the commit ended, so it never runs again.
                var unknown = refused.Code == SessionTransactions.CommitUnknown;
                return (
                    new CopyDatabaseReportDto(false, jobs.Count, total, 0, 0, unknown ? CommitUnknown : refused.Code, refused.Message, null, null),
                    !unknown && ConnectionLoss.Is(refused));
            }

            progress?.Report(new OperationProgress("completed", copied, total, null));
            return (new CopyDatabaseReportDto(true, jobs.Count, total, copied, zeroDates, null, null, null, null), false);
        }
        finally
        {
            await TransferTableUseCase.RollbackAsync(target, !ended);
            await TransferTableUseCase.RollbackAsync(source, snapshot);
        }
    }

    private async Task<(long Rows, long ZeroDates, Error? Failure)> CopyTableAsync(
        SessionHandle source, SessionHandle target, Job job, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var browse = source.Connector.DataBrowser.BuildReadAllCommand(new DataPageQuery(
            job.SourceId, [.. job.Columns.Select(m => new BrowseColumn(m.Source.Name, m.Source.IsPrimaryKey, m.Source.Kind))], [], [], PageSize: 1, AfterKey: null, Offset: 0));
        if (browse.IsFailure)
        {
            return (0, 0, browse.Error);
        }

        var read = browse.Value with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds };
        if (classifier.Classify(source.Context.ConnectorId.Value, read.Text) != StatementIntent.Read)
        {
            return (0, 0, new Error("transfer.generated_not_read", "The generated command is not a read and was not run.", ErrorCategory.Provider));
        }

        var editTarget = new DataEditTarget(job.TargetId, job.TargetColumns, []);
        var (before, after) = job.IdentityColumn is { } identity
            ? target.Connector.DataEditor.BuildIdentityCommands(editTarget, identity)
            : (null, null);
        var sink = new TransferTableUseCase.TransferSink(
            target, editTarget, job.Columns, limits.DefaultCommandTimeoutSeconds, BatchRows, null, job.Rows, progress);

        // SET IDENTITY_INSERT belongs to the session and survives a rollback: it is turned off whatever happens.
        var turnOff = before is not null;
        try
        {
            if (before is not null && await RunAsync(target, before, cancellationToken) is { } refused)
            {
                turnOff = false;
                return (0, 0, refused);
            }

            var streamed = await source.Connector.StreamingExecutor.StreamAsync(source.Session, read, sink, cancellationToken);
            if (streamed.IsFailure && sink.Fatal is null)
            {
                return (0, 0, streamed.IsCancelled ? Error.Cancelled : streamed.Error);
            }

            await sink.FlushAsync(cancellationToken);
            if (sink.Fatal is { } fatal)
            {
                return (0, 0, new Error(fatal.Code, fatal.Message, fatal.ConnectionLost ? ErrorCategory.Network : ErrorCategory.Provider));
            }

            if (before is null && after is not null && await RunAsync(target, after, cancellationToken) is { } sequence)
            {
                return (0, 0, sequence);
            }

            return (sink.Inserted, sink.ZeroDates, null);
        }
        finally
        {
            if (turnOff && after is not null)
            {
                await RunAsync(target, after, CancellationToken.None);
            }
        }
    }

    private async Task<Error?> RunAsync(SessionHandle target, DatabaseCommand command, CancellationToken cancellationToken)
    {
        var run = await target.Connector.QueryExecutor.ExecuteAsync(
            target.Session, command with { TimeoutSeconds = command.TimeoutSeconds ?? limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
        return run.IsCancelled ? Error.Cancelled : run.IsFailure ? run.Error : null;
    }
}
