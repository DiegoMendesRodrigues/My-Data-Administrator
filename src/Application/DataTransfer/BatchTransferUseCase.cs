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
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.DataTransfer;

/// <summary>
/// Creates and fills several tables in another open session (RF-MDA-044, ADR-MDA-073). The first call only analyses: structure,
/// plan of solutions, DDL and counts, with one confirmation tied to all of it. Each unit (a table, or a cycle of foreign keys),
/// referenced first, runs in one transaction with its rows, keys, indexes and foreign keys: it ends complete or not at all, and a
/// unit that needs a failed one is not started. Only targets with transactional DDL; nothing goes to the SQL history.
/// </summary>
internal sealed class BatchTransferUseCase(
    ISessionManager sessions,
    IListTablesUseCase listTables,
    IBatchTransferPlanner planner,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    MigrationRecorder migrationRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider,
    ILogger<BatchTransferUseCase> logger) : IBatchTransferUseCase
{
    private const string Operation = "data.transfer";
    private const int MaxTables = 500;
    private static readonly string[] TransactionalDialects = ["sqlite", "postgresql", "sqlserver", "duckdb"];

    private static readonly Action<ILogger, string, int, string, Exception?> UnitLog = LoggerMessage.Define<string, int, string>(
        LogLevel.Information, new EventId(1, "BatchUnit"), "Batch unit {Table} ({Tables} table(s)): {Outcome}");

    private static readonly Action<ILogger, string, Exception?> UnexpectedLog = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(2, "BatchUnexpected"), "Batch transfer failed with an unexpected {ExceptionType}");

    private sealed record Item(BatchPlannedTable Table, string SourceId, long Rows, IReadOnlyList<SchemaScriptStatement> Creates, IReadOnlyList<SchemaScriptStatement> Indexes, IReadOnlyList<SchemaScriptStatement> ForeignKeys)
    {
        public IEnumerable<SchemaScriptStatement> Statements => Creates.Concat(Indexes).Concat(ForeignKeys);
    }

    private sealed record Analysis(IReadOnlyList<IReadOnlyList<Item>> Units, IReadOnlyList<BatchPlannedTable> Blocked, IReadOnlyList<SolutionItem> Solutions)
    {
        public IReadOnlyList<BatchTableAnalysisDto> Tables => [.. Units.SelectMany(u => u).Select(i => new BatchTableAnalysisDto(i.Table, i.Rows, [.. i.Statements]))];
    }

    public async Task<Result<BatchTransferReportDto>> ExecuteAsync(
        BatchTransferRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The confirmation is as old as it was when it arrived: analysing again may take longer than its lifetime.
        var presentedAt = timeProvider.GetUtcNow();
        if (request.Tables.Count is 0 or > MaxTables)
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
            foreach (var capability in new[] { CapabilityKeys.DataTransfer, CapabilityKeys.SchemaRead })
            {
                if (!handle.Capabilities.GetState(capability).IsUsable())
                {
                    return ApplicationErrors.CapabilityUnsupported(capability);
                }
            }
        }

        foreach (var capability in new[] { CapabilityKeys.Transactions, CapabilityKeys.SchemaTransactionalDdl })
        {
            if (!target.Capabilities.GetState(capability).IsUsable())
            {
                return ApplicationErrors.CapabilityUnsupported(capability);
            }
        }

        var database = target.Context.DatabaseOrCatalog ?? target.Context.ConnectorId.Value;
        var assessment = Assess(target, StatementIntent.Write, database);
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
                    var analysed = await AnalyseAsync(request, source, target, progress, linked.Token);
                    if (analysed.IsFailure)
                    {
                        return analysed.IsCancelled ? Result<BatchTransferReportDto>.Cancelled() : analysed.Error!;
                    }

                    var analysis = analysed.Value;
                    var snapshot = source.Connector.SnapshotIsolationLevel is not null;
                    BatchTransferReportDto Answer(bool applied, IReadOnlyList<BatchUnitReport> units, ConfirmationRequestDto? confirmation) =>
                        new(applied, analysis.Tables, analysis.Blocked, analysis.Solutions, snapshot, units, confirmation);

                    if (analysis.Units.Count == 0)
                    {
                        return Answer(false, [], null);
                    }

                    var intent = analysis.Units.Any(u => u.Any(i => i.Creates.Count > 0)) ? StatementIntent.SchemaChange : StatementIntent.Write;
                    assessment = Assess(target, intent, database);
                    var hash = HashOf(request, analysis);
                    if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.TargetSessionId, hash, presentedAt))
                    {
                        var ticket = confirmationTokens.Issue(request.TargetSessionId, hash);
                        return Answer(false, [], new ConfirmationRequestDto(
                            ticket.Token, database, intent.ToString(), false, target.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc));
                    }

                    var reports = await ApplyAsync(source, target, analysis, intent, assessment, progress, linked.Token);
                    return Answer(analysis.Blocked.Count == 0 && reports.All(r => r.Status == BatchUnitStatus.Completed), reports, null);
                }
                catch (OperationCanceledException) when (linked.IsCancellationRequested)
                {
                    return Result<BatchTransferReportDto>.Cancelled();
                }
#pragma warning disable CA1031 // Whatever a driver throws is a failed transfer, which the user and the log must see.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    return Unexpected(ex);
                }
            }
        }
    }

    // A driver may put the value it could not read in the message of its exception: the log only gets the type.
    private Error Unexpected(Exception exception)
    {
        UnexpectedLog(logger, exception.GetType().FullName ?? exception.GetType().Name, null);
        return new Error("transfer.unexpected", exception.Message, ErrorCategory.Provider);
    }

    private RiskAssessment Assess(SessionHandle target, StatementIntent intent, string database) => riskEvaluator.Evaluate(new RiskRequest(
        intent, new SqlRiskFacts(StatementRisk.None, database), target.Context.Environment, target.Context.ReadOnly));

    private async Task<Result<Analysis>> AnalyseAsync(
        BatchTransferRequest request, SessionHandle source, SessionHandle target, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new OperationProgress("analyze", null, null, null));
        var from = await source.Connector.SchemaReader.ReadAsync(source.Session, null, cancellationToken);
        if (from.IsFailure)
        {
            return from.IsCancelled ? Result<Analysis>.Cancelled() : from.Error!;
        }

        var to = await target.Connector.SchemaReader.ReadAsync(target.Session, null, cancellationToken);
        if (to.IsFailure)
        {
            return to.IsCancelled ? Result<Analysis>.Cancelled() : to.Error!;
        }

        // Other databases that declare transactional DDL (Firebird) need the compensation path, which this use case does not have.
        if (!TransactionalDialects.Contains(to.Value.Dialect))
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.SchemaTransactionalDdl);
        }

        var sourceRefs = await listTables.ExecuteAsync(request.SourceSessionId, cancellationToken);
        if (sourceRefs.IsFailure)
        {
            return sourceRefs.IsCancelled ? Result<Analysis>.Cancelled() : sourceRefs.Error!;
        }

        var targetRefs = await listTables.ExecuteAsync(request.TargetSessionId, cancellationToken);
        if (targetRefs.IsFailure)
        {
            return targetRefs.IsCancelled ? Result<Analysis>.Cancelled() : targetRefs.Error!;
        }

        // Only the target tables that may be reused are counted: those named like a source table or like a chosen name.
        var wanted = from.Value.Tables.Select(t => t.Name).Concat(request.Tables.Select(t => t.TargetName).OfType<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targetRows = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in to.Value.Tables.Where(t => wanted.Contains(t.Name)))
        {
            var id = TableCopy.IdOf(targetRefs.Value, table.Schema, table.Name, to.Value.DatabaseName);
            if (id is null)
            {
                continue;
            }

            var counted = await TableCopy.CountAsync(target, id, classifier, limits, cancellationToken);
            if (counted.IsFailure)
            {
                return counted.IsCancelled ? Result<Analysis>.Cancelled() : counted.Error!;
            }

            targetRows[table.Schema is null ? table.Name : table.Schema + "." + table.Name] = counted.Value;
        }

        var plan = await planner.PlanAsync(
            new BatchPlanInput(from.Value, to.Value, request, targetRows, TableCopy.SameDatabase(source.Context, target.Context)),
            (probe, token) => ProbeAsync(source, probe, token),
            cancellationToken);

        var total = plan.Units.Sum(u => u.Count);
        var done = 0;
        var solutions = new List<SolutionItem>(plan.Solutions);
        var blocked = new List<BatchPlannedTable>(plan.Blocked);
        var units = new List<IReadOnlyList<Item>>();
        foreach (var unit in plan.Units)
        {
            var items = new List<Item>();
            var whole = true;
            foreach (var table in unit)
            {
                progress?.Report(new OperationProgress(table.Source.Name, ++done, total, "analyze"));
                var id = TableCopy.IdOf(sourceRefs.Value, table.Source.Schema, table.Source.Name, from.Value.DatabaseName);
                if (id is null)
                {
                    return Error.Validation("transfer.table_not_found", $"The table {table.Source.Name} could not be located.");
                }

                var rows = await TableCopy.CountAsync(source, id, classifier, limits, cancellationToken);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<Analysis>.Cancelled() : rows.Error!;
                }

                var notes = new List<SchemaScriptNote>();
                var creates = Render(target, from.Value.Dialect, table.Create is null ? [] : [table.Create with { Table = table.Create.Table with { Indexes = [] } }], notes);
                var indexes = Render(target, from.Value.Dialect, table.Indexes, notes);
                var keys = Render(target, from.Value.Dialect, table.ForeignKeys, notes);
                var failure = creates.Error ?? indexes.Error ?? keys.Error ?? notes.Where(n => n.Blocking).Select(n => Error.Validation(n.Code, n.Message)).FirstOrDefault();
                if (failure is not null)
                {
                    whole = false;
                    solutions.Add(new SolutionItem(table.Key, failure.Code, SolutionState.NoEquivalent, table.Key, failure.Message));
                    continue;
                }

                solutions.AddRange(notes.Select(n => new SolutionItem(
                    table.Key, n.Code, n.Code == "ddl.default_not_translated" ? SolutionState.NoEquivalent : SolutionState.Adapted, n.Target, n.Message)));
                items.Add(new Item(table, id, rows.Value, creates.Value, indexes.Value, keys.Value));
            }

            // A unit goes whole or not at all.
            if (whole)
            {
                units.Add(items);
            }
            else
            {
                blocked.AddRange(unit.Select(t => t with { Blocked = "batch.ddl_unsupported" }));
            }
        }

        return new Analysis(units, blocked, solutions);
    }

    private Result<IReadOnlyList<SchemaScriptStatement>> Render(
        SessionHandle target, string sourceDialect, IEnumerable<ISchemaChange> changes, List<SchemaScriptNote> notes)
    {
        var script = SchemaScripts.Render(target.Connector, [.. changes], [], sourceDialect);
        if (script.IsFailure)
        {
            return script.Error!;
        }

        notes.AddRange(script.Value.Notes);
        var connectorId = target.Context.ConnectorId.Value;
        foreach (var statement in script.Value.Statements)
        {
            if (SyncSupport.Check(connectorId, dialects.Resolve(connectorId).Id, statement.Text, classifier, splitter) is { } refused)
            {
                return refused;
            }
        }

        return Result<IReadOnlyList<SchemaScriptStatement>>.Success(script.Value.Statements);
    }

    // A probe that cannot run says "not verified" instead of stopping the analysis.
    private async Task<long?> ProbeAsync(SessionHandle source, SchemaProbe probe, CancellationToken cancellationToken)
    {
        var built = source.Connector.AdminActions.BuildSchemaProbe(probe);
        if (built.IsFailure || classifier.Classify(source.Context.ConnectorId.Value, built.Value.Text) != StatementIntent.Read)
        {
            return null;
        }

        var run = await source.Connector.QueryExecutor.ExecuteAsync(
            source.Session, built.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (run.IsFailure)
        {
            return null;
        }

        foreach (var set in run.Value.ResultSets)
        {
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                // MAX of no rows is NULL: nothing to fit.
                return row.Count > 0 && row[0] is { } cell and not DBNull ? System.Convert.ToInt64(cell, CultureInfo.InvariantCulture) : 0L;
            }
        }

        return null;
    }

    private static string HashOf(BatchTransferRequest request, Analysis analysis)
    {
        var text = new StringBuilder("batch|");
        void Add(string value) => text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append('|');
        Add(request.SourceSessionId.ToString("N"));
        Add(request.TargetSessionId.ToString("N"));
        foreach (var unit in analysis.Units)
        {
            Add("unit");
            foreach (var item in unit)
            {
                Add(item.SourceId);
                Add(item.Table.Key);
                Add(item.Table.Action.ToString());
                Add(item.Rows.ToString(CultureInfo.InvariantCulture));
                foreach (var column in item.Table.Columns)
                {
                    Add(column);
                }

                foreach (var statement in item.Statements)
                {
                    Add(statement.Text);
                }
            }
        }

        foreach (var table in analysis.Blocked)
        {
            Add("blocked " + table.Key + " " + table.Blocked);
        }

        foreach (var item in analysis.Solutions)
        {
            Add(item.Table + " " + item.Code + " " + item.Object);
        }

        return TextHash.Sha256(text.ToString());
    }

    private async Task<IReadOnlyList<BatchUnitReport>> ApplyAsync(
        SessionHandle source,
        SessionHandle target,
        Analysis analysis,
        StatementIntent intent,
        RiskAssessment assessment,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var reports = new List<BatchUnitReport>();
        var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = analysis.Units.Sum(u => u.Count);
        var position = 0;
        Error? stop = null;

        // One snapshot of the source for every unit, where it costs the writers nothing.
        var snapshot = false;
        if (source.Connector.SnapshotIsolationLevel is { } level)
        {
            snapshot = (await source.Session.BeginTransactionAsync(new TransactionOptions(level, true), cancellationToken)).IsSuccess;
        }

        try
        {
            foreach (var unit in analysis.Units)
            {
                var names = unit.Select(i => i.Table.Key).ToList();
                var needs = unit.SelectMany(i => i.Table.DependsOn).FirstOrDefault(missing.Contains);
                if (needs is not null || stop is not null || cancellationToken.IsCancellationRequested)
                {
                    missing.UnionWith(names);
                    var cause = stop ?? (cancellationToken.IsCancellationRequested ? Error.Cancelled : null);
                    reports.Add(new BatchUnitReport(names, BatchUnitStatus.NotStarted, 0, needs is null ? cause?.Code : "batch.depends_on", cause?.Message, needs));
                    position += unit.Count;
                    continue;
                }

                var started = timeProvider.GetUtcNow();
                long rows = 0;
                Error? failure;
                try
                {
                    (rows, failure) = await RunUnitAsync(source, target, unit, position, total, progress, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    failure = Error.Cancelled;
                }
#pragma warning disable CA1031 // The unit is already undone; the others are still reported.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    failure = Unexpected(ex);
                }

                position += unit.Count;
                var status = failure is null ? BatchUnitStatus.Completed
                    : failure.Code == SessionTransactions.CommitUnknown ? BatchUnitStatus.Unknown : BatchUnitStatus.Failed;
                if (failure is not null)
                {
                    missing.UnionWith(names);

                    // Without a connection nothing else can run.
                    if (ConnectionLoss.Is(failure) || status == BatchUnitStatus.Unknown)
                    {
                        stop = failure;
                    }
                }

                reports.Add(new BatchUnitReport(names, status, failure is null ? rows : 0, failure?.Code, failure?.Message));
                UnitLog(logger, names[0], names.Count, failure?.Code ?? "completed", null);
                await RecordAsync(target, unit, intent, assessment, started, rows, status, failure);
            }
        }
        finally
        {
            await TableCopy.RollbackAsync(source, snapshot);
        }

        return reports;
    }

    private async Task RecordAsync(
        SessionHandle target,
        IReadOnlyList<Item> unit,
        StatementIntent intent,
        RiskAssessment assessment,
        DateTimeOffset started,
        long rows,
        BatchUnitStatus status,
        Error? failure)
    {
        var statements = unit.SelectMany(i => i.Statements).ToList();
        var hash = TextHash.Sha256(string.Join('|', unit.Select(i => i.Table.Key)) + "\n" + string.Join("\n;\n", statements.Select(s => s.Text)));
        var cancelled = failure?.Code == Error.Cancelled.Code;
        if (statements.Count > 0)
        {
            var run = status == BatchUnitStatus.Completed ? MigrationStatus.Applied
                : cancelled ? MigrationStatus.Cancelled
                : status == BatchUnitStatus.Unknown ? MigrationStatus.Failed : MigrationStatus.RolledBack;
            await migrationRecorder.RecordAsync(new MigrationRun(
                Guid.NewGuid(), target.Context.ConnectionId, started, run, statements.Count,
                status == BatchUnitStatus.Completed ? statements.Count : 0, false, hash, failure?.Code));
        }

        await auditRecorder.RecordAsync(new AuditEntry(
            target.Context, Guid.NewGuid(), intent, assessment, true, hash, (int)Math.Min(status == BatchUnitStatus.Completed ? rows : 0, int.MaxValue),
            status == BatchUnitStatus.Completed ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, failure?.Code, Operation));
    }

    // One transaction: tables, rows, indexes, foreign keys, commit. Anything else leaves the target as it was.
    private async Task<(long Rows, Error? Failure)> RunUnitAsync(
        SessionHandle source,
        SessionHandle target,
        IReadOnlyList<Item> unit,
        int position,
        int total,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var begun = await target.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
        if (begun.IsFailure)
        {
            return (0, begun.IsCancelled ? Error.Cancelled : begun.Error);
        }

        var ended = false;
        long copied = 0;
        try
        {
            // SQLite checks the foreign keys at the commit, so a cycle can be filled.
            if (target.Context.ConnectorId.Value == "sqlite"
                && await TableCopy.RunAsync(target, new DatabaseCommand("PRAGMA defer_foreign_keys = ON", new Dictionary<string, object?>(), null, false), limits, cancellationToken) is { } pragma)
            {
                return (0, pragma);
            }

            var before = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, cancellationToken);
            if (before.IsFailure)
            {
                return (0, before.IsCancelled ? Error.Cancelled : before.Error);
            }

            progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "create"));
            if (await RunAllAsync(target, unit.SelectMany(i => i.Creates), cancellationToken) is { } notCreated)
            {
                return (0, notCreated);
            }

            var after = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, cancellationToken);
            if (after.IsFailure)
            {
                return (0, after.IsCancelled ? Error.Cancelled : after.Error);
            }

            var known = before.Value.Select(t => t.ObjectId).ToHashSet(StringComparer.Ordinal);
            var created = after.Value.Where(t => !known.Contains(t.ObjectId)).ToList();
            foreach (var item in unit)
            {
                var planned = item.Table;
                var refs = planned.Create is null ? before.Value : created;
                var id = TableCopy.IdOf(refs, planned.Target.Schema, planned.Target.Name, null)
                    ?? (refs.Count(r => r.Name == planned.Target.Name) == 1 ? refs.First(r => r.Name == planned.Target.Name).ObjectId : null);
                if (id is null)
                {
                    return (0, new Error("transfer.table_not_found", $"The table {planned.Target.Name} could not be located.", ErrorCategory.Provider));
                }

                var sourceColumns = await BrowseTableDataUseCase.LoadColumnsAsync(source, item.SourceId, null, cancellationToken);
                if (sourceColumns.IsFailure)
                {
                    return (0, sourceColumns.IsCancelled ? Error.Cancelled : sourceColumns.Error);
                }

                var targetColumns = await BrowseTableDataUseCase.LoadColumnsAsync(target, id, null, cancellationToken);
                if (targetColumns.IsFailure)
                {
                    return (0, targetColumns.IsCancelled ? Error.Cancelled : targetColumns.Error);
                }

                var picked = sourceColumns.Value.Where(c => planned.Columns.Contains(c.Name, StringComparer.Ordinal)).ToList();
                var mapping = TableCopy.ResolveMapping(null, picked, targetColumns.Value);
                if (mapping.IsFailure || mapping.Value.Count != planned.Columns.Count)
                {
                    return (0, new Error("transfer.columns_mismatch", $"The table {planned.Target.Name} does not have all the columns.", ErrorCategory.Validation));
                }

                var identity = planned.Target.Columns.FirstOrDefault(c => c.IsIdentity)?.Name;
                var identityTarget = identity is null ? null : mapping.Value.FirstOrDefault(m => m.Target.Name.Equals(identity, StringComparison.OrdinalIgnoreCase))?.Target.Name;
                position++;
                var relay = progress is null ? null : new TableProgress(progress, $"{planned.Target.Name} ({position}/{total})");
                relay?.Report(new OperationProgress("transfer", 0, item.Rows, null));
                var job = new TableCopyJob(item.SourceId, id, mapping.Value, [.. targetColumns.Value.Select(c => c.Name)], identityTarget, item.Rows);
                var written = await TableCopy.CopyAsync(source, target, job, classifier, limits, relay, cancellationToken);
                if (written.Failure is { } failure)
                {
                    return (0, failure);
                }

                copied += written.Rows;
            }

            progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "index"));
            if (await RunAllAsync(target, unit.SelectMany(i => i.Indexes).Concat(unit.SelectMany(i => i.ForeignKeys)), cancellationToken) is { } notIndexed)
            {
                return (0, notIndexed);
            }

            var refused = await SessionTransactions.CommitAsync(target.Session, cancellationToken);
            ended = true;
            return refused is null ? (copied, null) : (0, refused);
        }
        finally
        {
            await TableCopy.RollbackAsync(target, !ended);
        }
    }

    private async Task<Error?> RunAllAsync(SessionHandle target, IEnumerable<SchemaScriptStatement> statements, CancellationToken cancellationToken)
    {
        foreach (var statement in statements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = new DatabaseCommand(statement.Text, new Dictionary<string, object?>(), null, false);
            if (await TableCopy.RunAsync(target, command, limits, cancellationToken) is { } failure)
            {
                return failure;
            }
        }

        return null;
    }

    // The sink reports the rows of the table it is in; the batch adds which table that is.
    private sealed class TableProgress(IProgress<OperationProgress> inner, string table) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => inner.Report(new OperationProgress(table, value.Completed, value.Total, "copy"));
    }
}
