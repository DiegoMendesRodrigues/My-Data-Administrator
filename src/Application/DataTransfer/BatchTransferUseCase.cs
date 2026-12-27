using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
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
/// referenced first, ends complete or not at all, and a unit that needs a failed one is not started. With transactional DDL a
/// unit is one transaction; MySQL, MariaDB, Oracle and Firebird create the structure first, copy the rows in one transaction
/// and, on failure, drop only the tables this run created. Nothing goes to the SQL history.
/// </summary>
internal sealed partial class BatchTransferUseCase(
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
    ITransferUnitRepository leftovers,
    TimeProvider timeProvider,
    ILogger<BatchTransferUseCase> logger) : IBatchTransferUseCase
{
    private const string Operation = "data.transfer";
    private const int MaxTables = 500;
    private const string UndoOperation = "data.transfer.undo";
    private static readonly string[] TransactionalDialects = ["sqlite", "postgresql", "sqlserver", "duckdb"];
    private static readonly string[] CompensatingDialects = ["mysql", "mariadb", "oracle", "firebird"];

    private static readonly Action<ILogger, string, int, string, Exception?> UnitLog = LoggerMessage.Define<string, int, string>(
        LogLevel.Information, new EventId(1, "BatchUnit"), "Batch unit {Table} ({Tables} table(s)): {Outcome}");

    private static readonly Action<ILogger, string, Exception?> UnexpectedLog = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(2, "BatchUnexpected"), "Batch transfer failed with an unexpected {ExceptionType}");

    // A foreign key statement; Late ones run after the rows are committed (cycles, and keys that skip existing rows).
    private sealed record KeyStatement(SchemaForeignKey Key, SchemaScriptStatement Statement, bool Late);

    private sealed record Item(
        BatchPlannedTable Table,
        string SourceId,
        long Rows,
        IReadOnlyList<SchemaScriptStatement> Creates,
        IReadOnlyList<SchemaScriptStatement> Indexes,
        IReadOnlyList<KeyStatement> ForeignKeys,
        IReadOnlyList<KeyStatement> Fallbacks,
        SchemaScriptStatement? Drop)
    {
        public IEnumerable<SchemaScriptStatement> Statements => Creates.Concat(Indexes).Concat(ForeignKeys.Select(k => k.Statement));
    }

    private sealed record Analysis(
        IReadOnlyList<IReadOnlyList<Item>> Units,
        IReadOnlyList<BatchPlannedTable> Blocked,
        IReadOnlyList<SolutionItem> Solutions,
        bool Compensates,
        SchemaSnapshot Source,
        string TargetDialect)
    {
        public IReadOnlyList<BatchTableAnalysisDto> Tables => [.. Units.SelectMany(u => u).Select(i => new BatchTableAnalysisDto(i.Table, i.Rows, [.. i.Statements]))];

        public IReadOnlyList<string> Drops => [.. Units.SelectMany(u => u).Where(i => i.Drop is not null).Select(i => i.Table.Key)];

        public IReadOnlyList<string> FallbackNames => [.. Units.SelectMany(u => u).SelectMany(i => i.Fallbacks.Select(f => $"{i.Table.Key} ({string.Join(", ", f.Key.Columns)})"))];
    }

    // How the run of one unit ended, and what of it is in the target.
    private sealed record UnitOutcome(BatchUnitStatus Status, long Rows, Error? Failure)
    {
        public static UnitOutcome Done(long rows) => new(BatchUnitStatus.Completed, rows, null);

        public static UnitOutcome Failed(Error failure) =>
            new(failure.Code == SessionTransactions.CommitUnknown ? BatchUnitStatus.Unknown : BatchUnitStatus.Failed, 0, failure);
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

        if (!target.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.Transactions);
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
                        new(applied, analysis.Tables, analysis.Blocked, analysis.Solutions, snapshot, units, confirmation, analysis.Drops, analysis.FallbackNames);

                    if (analysis.Units.Count == 0)
                    {
                        return Answer(false, [], null);
                    }

                    var intent = analysis.Units.Any(u => u.Any(i => i.Creates.Count > 0)) ? StatementIntent.SchemaChange : StatementIntent.Write;
                    // A failure may drop what was just created: that is asked about as a destructive change.
                    assessment = Assess(target, intent, database, analysis.Drops.Count > 0 ? StatementRisk.Destructive : StatementRisk.None);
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

    private RiskAssessment Assess(SessionHandle target, StatementIntent intent, string database, StatementRisk risk = StatementRisk.None) =>
        riskEvaluator.Evaluate(new RiskRequest(intent, new SqlRiskFacts(risk, database), target.Context.Environment, target.Context.ReadOnly));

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

        // Firebird declares transactional DDL but cannot safely fill a table created in the same transaction.
        var compensates = CompensatingDialects.Contains(to.Value.Dialect);
        if (!compensates && (!TransactionalDialects.Contains(to.Value.Dialect) || !target.Capabilities.GetState(CapabilityKeys.SchemaTransactionalDdl).IsUsable()))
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
                var keys = new List<KeyStatement>();
                var fallbacks = new List<KeyStatement>();
                var failure = creates.Error ?? indexes.Error;
                foreach (var change in table.ForeignKeys)
                {
                    var late = !compensates || change.SkipExisting || unit.Any(u => Refers(change.ForeignKey, u.Target));
                    var rendered = Render(target, from.Value.Dialect, [change], notes);
                    failure ??= rendered.Error;
                    if (rendered.IsFailure)
                    {
                        continue;
                    }

                    keys.AddRange(rendered.Value.Select(s => new KeyStatement(change.ForeignKey, s, late)));

                    // The second plan, confirmed with the first: the key holds for new rows only.
                    if (!change.SkipExisting && to.Value.Dialect is "postgresql" or "sqlserver" or "oracle")
                    {
                        var second = Render(target, from.Value.Dialect, [change with { SkipExisting = true }], []);
                        if (second.IsSuccess)
                        {
                            fallbacks.AddRange(second.Value.Select(s => new KeyStatement(change.ForeignKey, s, true)));
                        }
                    }
                }

                SchemaScriptStatement? drop = null;
                if (compensates && table.Create is not null)
                {
                    var rendered = Render(target, to.Value.Dialect, [new DropTableChange(table.Target)], []);
                    failure ??= rendered.Error;
                    drop = rendered.IsSuccess ? rendered.Value.SingleOrDefault() : null;
                    if (drop is null)
                    {
                        failure ??= Error.Validation("ddl.drop_not_rendered", "The table could not be undone if it failed; it is not created.");
                    }
                }

                failure ??= notes.Where(n => n.Blocking).Select(n => Error.Validation(n.Code, n.Message)).FirstOrDefault();
                if (failure is not null)
                {
                    whole = false;
                    solutions.Add(new SolutionItem(table.Key, failure.Code, SolutionState.NoEquivalent, table.Key, failure.Message));
                    continue;
                }

                solutions.AddRange(notes.Select(n => new SolutionItem(
                    table.Key, n.Code, n.Code == "ddl.default_not_translated" ? SolutionState.NoEquivalent : SolutionState.Adapted, n.Target, n.Message)));
                items.Add(new Item(table, id, rows.Value, creates.Value, indexes.Value, keys, fallbacks, drop));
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

        return new Analysis(units, blocked, solutions, compensates, from.Value, to.Value.Dialect);
    }

    private static bool Refers(SchemaForeignKey key, SchemaTable table) =>
        key.ReferencedTable.Equals(table.Name, StringComparison.OrdinalIgnoreCase)
        && (key.ReferencedSchema is null || table.Schema is null || key.ReferencedSchema.Equals(table.Schema, StringComparison.OrdinalIgnoreCase));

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

                foreach (var fallback in item.Fallbacks)
                {
                    Add("fallback " + fallback.Statement.Text);
                }

                Add("drop " + item.Drop?.Text);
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
                var run = await TryUnitAsync(source, target, analysis, unit, position, total, assessment, progress, cancellationToken);
                var used = unit;
                var fallback = false;

                // The confirmed second plan keeps the rule for new rows, so it is applied without asking again, once.
                if (run is { Status: BatchUnitStatus.Failed } && !cancellationToken.IsCancellationRequested && !ConnectionLoss.Is(run.Failure!)
                    && await SecondPlanAsync(source, unit, cancellationToken) is { } second)
                {
                    await RecordAsync(target, unit, intent, assessment, started, run);
                    used = second;
                    fallback = true;
                    started = timeProvider.GetUtcNow();
                    run = await TryUnitAsync(source, target, analysis, used, position, total, assessment, progress, cancellationToken);
                }

                position += unit.Count;
                var failure = run.Failure;
                IReadOnlyList<BatchDroppedRule>? suggestions = null;
                if (failure is not null)
                {
                    missing.UnionWith(names);

                    // Without a connection nothing else can run.
                    if (ConnectionLoss.Is(failure) || run.Status == BatchUnitStatus.Unknown)
                    {
                        stop = failure;
                    }
                    else if (run.Status == BatchUnitStatus.Failed && !cancellationToken.IsCancellationRequested)
                    {
                        suggestions = await SuggestAsync(source, analysis, used, cancellationToken);
                    }
                }

                reports.Add(new BatchUnitReport(
                    names, run.Status, run.Status == BatchUnitStatus.Completed ? run.Rows : 0, failure?.Code, failure?.Message, null, suggestions, fallback));
                UnitLog(logger, names[0], names.Count, failure?.Code ?? "completed", null);
                await RecordAsync(target, used, intent, assessment, started, run);
            }
        }
        finally
        {
            await TableCopy.RollbackAsync(source, snapshot);
        }

        return reports;
    }

    private async Task RecordAsync(
        SessionHandle target, IReadOnlyList<Item> unit, StatementIntent intent, RiskAssessment assessment, DateTimeOffset started, UnitOutcome run)
    {
        var statements = unit.SelectMany(i => i.Statements).ToList();
        var hash = TextHash.Sha256(string.Join('|', unit.Select(i => i.Table.Key)) + "\n" + string.Join("\n;\n", statements.Select(s => s.Text)));
        var cancelled = run.Failure?.Code == Error.Cancelled.Code;
        var done = run.Status == BatchUnitStatus.Completed;
        if (statements.Count > 0)
        {
            var status = run.Status switch
            {
                BatchUnitStatus.Completed => MigrationStatus.Applied,
                BatchUnitStatus.Incomplete => MigrationStatus.PartiallyApplied,
                BatchUnitStatus.Unknown => MigrationStatus.Failed,
                _ => cancelled ? MigrationStatus.Cancelled : MigrationStatus.RolledBack,
            };
            await migrationRecorder.RecordAsync(new MigrationRun(
                Guid.NewGuid(), target.Context.ConnectionId, started, status, statements.Count, done ? statements.Count : 0, false, hash, run.Failure?.Code));
        }

        await auditRecorder.RecordAsync(new AuditEntry(
            target.Context, Guid.NewGuid(), intent, assessment, true, hash, (int)Math.Min(done ? run.Rows : 0, int.MaxValue),
            done ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, run.Failure?.Code, Operation));
    }

    // Whatever happens, the unit has an outcome.
    private async Task<UnitOutcome> TryUnitAsync(
        SessionHandle source,
        SessionHandle target,
        Analysis analysis,
        IReadOnlyList<Item> unit,
        int position,
        int total,
        RiskAssessment assessment,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            return analysis.Compensates && unit.Any(i => i.Creates.Count > 0)
                ? await RunCompensatedAsync(source, target, analysis, unit, position, total, assessment, progress, cancellationToken)
                : await RunUnitAsync(source, target, unit, position, total, progress, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return UnitOutcome.Failed(Error.Cancelled);
        }
#pragma warning disable CA1031 // The unit is already undone; the others are still reported.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return UnitOutcome.Failed(Unexpected(ex));
        }
    }

    // One transaction: tables, rows, indexes, foreign keys, commit. Anything else leaves the target as it was.
    private async Task<UnitOutcome> RunUnitAsync(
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
            return UnitOutcome.Failed(begun.IsCancelled ? Error.Cancelled : begun.Error!);
        }

        var ended = false;
        try
        {
            // SQLite checks the foreign keys at the commit, so a cycle can be filled.
            if (target.Context.ConnectorId.Value == "sqlite"
                && await TableCopy.RunAsync(target, new DatabaseCommand("PRAGMA defer_foreign_keys = ON", new Dictionary<string, object?>(), null, false), limits, cancellationToken) is { } pragma)
            {
                return UnitOutcome.Failed(pragma);
            }

            var before = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, cancellationToken);
            if (before.IsFailure)
            {
                return UnitOutcome.Failed(before.IsCancelled ? Error.Cancelled : before.Error!);
            }

            progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "create"));
            if (await RunAllAsync(target, unit.SelectMany(i => i.Creates), cancellationToken) is { } notCreated)
            {
                return UnitOutcome.Failed(notCreated);
            }

            var (rows, failure, _) = await CopyUnitAsync(source, target, unit, before.Value, position, total, progress, cancellationToken);
            if (failure is not null)
            {
                return UnitOutcome.Failed(failure);
            }

            progress?.Report(new OperationProgress(unit[0].Table.Target.Name, null, null, "index"));
            if (await RunAllAsync(target, unit.SelectMany(i => i.Indexes).Concat(unit.SelectMany(i => i.ForeignKeys).Select(k => k.Statement)), cancellationToken) is { } notIndexed)
            {
                return UnitOutcome.Failed(notIndexed);
            }

            var refused = await SessionTransactions.CommitAsync(target.Session, cancellationToken);
            ended = true;
            return refused is null ? UnitOutcome.Done(rows) : UnitOutcome.Failed(refused);
        }
        finally
        {
            await TableCopy.RollbackAsync(target, !ended);
        }
    }

    // The rows of every table of the unit, into the tables as they are in the target now.
    private async Task<(long Rows, Error? Failure, IReadOnlyList<long> PerTable)> CopyUnitAsync(
        SessionHandle source,
        SessionHandle target,
        IReadOnlyList<Item> unit,
        IReadOnlyList<TableRefDto> before,
        int position,
        int total,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var copied = new long[unit.Count];
        (long, Error?, IReadOnlyList<long>) Fail(Error error) => (copied.Sum(), error, copied);

        var after = await listTables.ExecuteAsync(target.Session.Descriptor.SessionId.Value, cancellationToken);
        if (after.IsFailure)
        {
            return Fail(after.IsCancelled ? Error.Cancelled : after.Error!);
        }

        var known = before.Select(t => t.ObjectId).ToHashSet(StringComparer.Ordinal);
        var created = after.Value.Where(t => !known.Contains(t.ObjectId)).ToList();
        for (var i = 0; i < unit.Count; i++)
        {
            var item = unit[i];
            var planned = item.Table;
            var id = TargetId(planned, planned.Create is null ? before : created, target.Context.DatabaseOrCatalog);
            if (id is null)
            {
                return Fail(new Error("transfer.table_not_found", $"The table {planned.Target.Name} could not be located.", ErrorCategory.Provider));
            }

            var sourceColumns = await BrowseTableDataUseCase.LoadColumnsAsync(source, item.SourceId, null, cancellationToken);
            if (sourceColumns.IsFailure)
            {
                return Fail(sourceColumns.IsCancelled ? Error.Cancelled : sourceColumns.Error!);
            }

            var targetColumns = await BrowseTableDataUseCase.LoadColumnsAsync(target, id, null, cancellationToken);
            if (targetColumns.IsFailure)
            {
                return Fail(targetColumns.IsCancelled ? Error.Cancelled : targetColumns.Error!);
            }

            var picked = sourceColumns.Value.Where(c => planned.Columns.Contains(c.Name, StringComparer.Ordinal)).ToList();
            var mapping = TableCopy.ResolveMapping(null, picked, targetColumns.Value);
            if (mapping.IsFailure || mapping.Value.Count != planned.Columns.Count)
            {
                return Fail(new Error("transfer.columns_mismatch", $"The table {planned.Target.Name} does not have all the columns.", ErrorCategory.Validation));
            }

            var identity = planned.Target.Columns.FirstOrDefault(c => c.IsIdentity)?.Name;
            var identityTarget = identity is null ? null : mapping.Value.FirstOrDefault(m => m.Target.Name.Equals(identity, StringComparison.OrdinalIgnoreCase))?.Target.Name;
            var relay = progress is null ? null : new TableProgress(progress, $"{planned.Target.Name} ({position + i + 1}/{total})");
            relay?.Report(new OperationProgress("transfer", 0, item.Rows, null));
            var job = new TableCopyJob(item.SourceId, id, mapping.Value, [.. targetColumns.Value.Select(c => c.Name)], identityTarget, item.Rows);
            var written = await TableCopy.CopyAsync(source, target, job, classifier, limits, relay, cancellationToken);
            if (written.Failure is { } failure)
            {
                return Fail(failure);
            }

            copied[i] = written.Rows;
        }

        return (copied.Sum(), null, copied);
    }

    // MySQL lists every database of the server, and its snapshot has no schema: the open database tells the tables apart.
    internal static string? TargetId(BatchPlannedTable planned, IReadOnlyList<TableRefDto> refs, string? database) =>
        TableCopy.IdOf(refs, planned.Target.Schema, planned.Target.Name, database)
        ?? (refs.Count(r => r.Name == planned.Target.Name) == 1 ? refs.First(r => r.Name == planned.Target.Name).ObjectId : null);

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
