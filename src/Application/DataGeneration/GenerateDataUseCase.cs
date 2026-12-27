using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Generation;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Generation;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.DataGeneration;

/// <summary>
/// Writes fictitious rows (RF-MDA-036, ADR-MDA-077). It only inserts. The first call asks, with every table and quantity; the
/// token is tied to the whole plan. Tables linked by foreign keys share one transaction: the group ends whole or is undone,
/// finished groups stay, independent ones go on and a lost connection stops everything. Without transactions it stops at the
/// first failure and says what stayed. Memory holds one batch and the keys of the references. The audit trail keeps counts and
/// the hash, never values; nothing goes to the SQL history or to the log with values.
/// </summary>
internal sealed class GenerateDataUseCase(
    ISessionManager sessions,
    GenerationAnalysis analysis,
    IRowGeneratorFactory generators,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider,
    ILogger<GenerateDataUseCase> logger) : IGenerateDataUseCase
{
    private const string Operation = "data.generate";
    private const int BatchRows = 500;
    private const int ProgressEveryRows = 1_000;

    private static readonly Action<ILogger, string, Exception?> UnexpectedLog = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(1, "GenerateUnexpected"), "Data generation failed with an unexpected {ExceptionType}");

    public async Task<Result<GenerationReportDto>> ExecuteAsync(
        GenerationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var presentedAt = timeProvider.GetUtcNow();
        var found = GenerationAnalysis.Session(sessions, request);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var handle = found.Value;
        var database = handle.Context.DatabaseOrCatalog ?? handle.Context.ConnectorId.Value;
        var assessment = riskEvaluator.Evaluate(new RiskRequest(
            StatementIntent.Write, new SqlRiskFacts(StatementRisk.None, database), handle.Context.Environment, handle.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, false, string.Empty, 0,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
            return ApplicationErrors.ReadOnlyViolation;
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
            try
            {
                var analysed = await analysis.AnalyseAsync(handle, request, progress, linked.Token);
                if (analysed.IsFailure)
                {
                    return analysed.IsCancelled ? Result<GenerationReportDto>.Cancelled() : analysed.Error!;
                }

                var context = analysed.Value;
                var plan = context.Plan;
                var transactional = handle.Capabilities.GetState(CapabilityKeys.Transactions).IsUsable();
                var production = handle.Context.Environment == EnvironmentKind.Production;
                if (plan.Steps.Count == 0)
                {
                    return new GenerationReportDto(plan, [], transactional, null, production);
                }

                var hash = HashOf(request, plan);
                if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash, presentedAt))
                {
                    var ticket = confirmationTokens.Issue(request.SessionId, hash);
                    return new GenerationReportDto(plan, [], transactional, new ConfirmationRequestDto(
                        ticket.Token, database, StatementIntent.Write.ToString(), false, production, ticket.ExpiresAtUtc), production);
                }

                // Everything is prepared before the first row, so that a table that cannot be written stops nothing halfway.
                var prepared = new Dictionary<string, PreparedTable>(StringComparer.Ordinal);
                foreach (var table in plan.Tables.Where(t => t.Blocked is null))
                {
                    var one = await analysis.PrepareAsync(handle, context, table, request.Seed, linked.Token);
                    if (one.IsFailure)
                    {
                        return one.IsCancelled ? Result<GenerationReportDto>.Cancelled() : one.Error!;
                    }

                    prepared[table.Key] = one.Value;
                }

                var results = await ApplyAsync(handle, context, prepared, transactional, assessment, hash, progress, linked.Token);
                return new GenerationReportDto(plan, results, transactional, null, production);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<GenerationReportDto>.Cancelled();
            }
        }
    }

    /// <summary>Canonical hash of everything the user confirmed: tables, quantities, empty keys, seed and generators.</summary>
    internal static string HashOf(GenerationRequest request, GenerationPlan plan)
    {
        var text = new StringBuilder("generate|");
        void Add(string? value) => text.Append(value is null ? "~" : value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value).Append('|');
        Add(request.SessionId.ToString("N"));
        Add(request.Seed.ToString(CultureInfo.InvariantCulture));
        foreach (var table in plan.Tables)
        {
            Add(table.Key);
            Add(table.Rows.ToString(CultureInfo.InvariantCulture));
            Add(table.Blocked?.Code);
            Add(table.IncludedBy);
            foreach (var column in table.Columns)
            {
                Add(column.Name);
                Add(column.Generator);
                Add(column.NullPercent.ToString(CultureInfo.InvariantCulture));
                Add(column.Argument);
            }
        }

        foreach (var step in plan.Steps)
        {
            Add(step.Table);
            Add(step.Rows.ToString(CultureInfo.InvariantCulture));
            Add(string.Join(',', step.EmptyReferences));
        }

        return TextHash.Sha256(text.ToString());
    }

    private sealed record GroupOutcome(GenerationStatus Status, Error? Failure, string? FailedTable);

    private async Task<IReadOnlyList<GenerationTableResult>> ApplyAsync(
        SessionHandle handle,
        GenerationContext context,
        Dictionary<string, PreparedTable> prepared,
        bool transactional,
        RiskAssessment assessment,
        string hash,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var plan = context.Plan;
        var total = plan.Steps.Sum(s => (long)s.Rows);
        var written = prepared.Keys.ToDictionary(k => k, _ => 0L, StringComparer.Ordinal);
        var results = new List<GenerationTableResult>();
        long done = 0;
        var stop = false;
        foreach (var group in plan.Tables.Where(t => t.Blocked is null).GroupBy(t => t.Group))
        {
            var keys = group.Select(t => t.Key).ToList();
            if (stop || cancellationToken.IsCancellationRequested)
            {
                results.AddRange(keys.Select(k => new GenerationTableResult(k, 0, GenerationStatus.NotStarted)));
                continue;
            }

            GroupOutcome outcome;
            var steps = plan.Steps.Where(s => keys.Contains(s.Table)).ToList();
            try
            {
                outcome = await GroupAsync(handle, context, prepared, steps, transactional, written, (rows, table) =>
                {
                    done += rows;
                    if (done % ProgressEveryRows < BatchRows || done >= total)
                    {
                        progress?.Report(new OperationProgress(table, done, total, "write"));
                    }
                }, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                outcome = new GroupOutcome(GenerationStatus.Failed, Error.Cancelled, null);
            }
#pragma warning disable CA1031 // The group is already undone; the report still says what stayed.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // A driver may put a value in the message of its exception: the log only gets the type.
                UnexpectedLog(logger, ex.GetType().FullName ?? ex.GetType().Name, null);
                outcome = new GroupOutcome(GenerationStatus.Failed, new Error("generate.unexpected", ex.Message, ErrorCategory.Provider), null);
            }

            var undone = transactional && outcome.Status == GenerationStatus.Failed;
            foreach (var key in keys)
            {
                var rows = undone ? 0 : written[key];
                var failed = outcome.Failure is not null && (outcome.FailedTable is null || outcome.FailedTable == key || transactional);
                var status = outcome.Status == GenerationStatus.Completed || (!failed && rows > 0) ? GenerationStatus.Completed
                    : !transactional && key != outcome.FailedTable && rows == 0 ? GenerationStatus.NotStarted
                    : outcome.Status;
                var isCulprit = key == outcome.FailedTable;
                results.Add(new GenerationTableResult(
                    key,
                    rows,
                    status,
                    status == GenerationStatus.Completed ? null : outcome.Failure?.Code,
                    status == GenerationStatus.Completed || !isCulprit ? null : outcome.Failure?.Message,
                    rows > 0 ? KeyRange(prepared[key], rows) : null,
                    isCulprit && outcome.Failure is { } failure ? Suggest(prepared[key], failure) : null));
            }

            var succeeded = outcome.Status == GenerationStatus.Completed;
            var cancelled = outcome.Failure?.Code == Error.Cancelled.Code;
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Write, assessment, true, hash,
                (int)Math.Min(undone ? 0 : keys.Sum(k => written[k]), int.MaxValue),
                succeeded ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, outcome.Failure?.Code, Operation));

            // Without a connection, or without knowing what stayed, or without transactions, nothing else runs.
            stop = outcome.Failure is { } error
                && (!transactional || outcome.Status == GenerationStatus.Unknown || ConnectionLoss.Is(error));
        }

        return results;
    }

    private async Task<GroupOutcome> GroupAsync(
        SessionHandle handle,
        GenerationContext context,
        Dictionary<string, PreparedTable> prepared,
        IReadOnlyList<GenerationStep> steps,
        bool transactional,
        Dictionary<string, long> written,
        Action<int, string> advanced,
        CancellationToken cancellationToken)
    {
        if (transactional)
        {
            var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return new GroupOutcome(GenerationStatus.Failed, begun.IsCancelled ? Error.Cancelled : begun.Error!, null);
            }
        }

        var ended = !transactional;
        var rowGenerators = new Dictionary<string, IRowGenerator>(StringComparer.Ordinal);
        try
        {
            foreach (var step in steps)
            {
                var table = prepared[step.Table];
                if (!rowGenerators.TryGetValue(step.Table, out var generator))
                {
                    generator = rowGenerators[step.Table] = generators.Create(table.Recipe);
                }

                for (var i = 0; i < table.Schema.ForeignKeys.Count; i++)
                {
                    var foreignKey = table.Schema.ForeignKeys[i];
                    var parent = SchemaOrder.Key(foreignKey.ReferencedSchema, foreignKey.ReferencedTable);
                    var self = parent == step.Table && context.Plan.SelfFirst.Contains(step.Table);
                    generator.SetEmpty(i, step.EmptyReferences.Contains(i));
                    if (self)
                    {
                        var referenced = foreignKey.ReferencedColumns.Select(c => table.Written.ToList().IndexOf(c)).ToList();
                        if (referenced.Any(c => c < 0))
                        {
                            return new GroupOutcome(GenerationStatus.Failed, Error.Validation(
                                "generate.self_reference_unknown", "The first row cannot point at itself: its key is not written by the application."), step.Table);
                        }

                        generator.SelfReference(i, referenced);
                    }
                    else if (!step.EmptyReferences.Contains(i))
                    {
                        // Read now, inside the transaction: the rows of this run are there with the keys the server gave them.
                        var keys = await analysis.ReferenceKeysAsync(handle, context, foreignKey, cancellationToken);
                        if (keys.IsFailure)
                        {
                            return new GroupOutcome(GenerationStatus.Failed, keys.IsCancelled ? Error.Cancelled : keys.Error!, step.Table);
                        }

                        if (keys.Value.Count == 0 && !SchemaOrder.IsOptional(table.Schema, foreignKey))
                        {
                            return new GroupOutcome(GenerationStatus.Failed, Error.Validation(
                                "generate.reference_empty", $"The table {parent} has no key to refer to."), step.Table);
                        }

                        generator.SetKeys(i, keys.Value);
                    }
                }

                var failure = await InsertAsync(handle, table, generator, step.Rows, rows =>
                {
                    written[step.Table] += rows;
                    advanced(rows, step.Table);
                }, cancellationToken);
                if (failure is not null)
                {
                    return new GroupOutcome(GenerationStatus.Failed, failure, step.Table);
                }
            }

            if (transactional)
            {
                var refused = await SessionTransactions.CommitAsync(handle.Session, cancellationToken);
                ended = true;
                if (refused is not null)
                {
                    return new GroupOutcome(
                        refused.Code == SessionTransactions.CommitUnknown ? GenerationStatus.Unknown : GenerationStatus.Failed, refused, steps[^1].Table);
                }
            }

            return new GroupOutcome(GenerationStatus.Completed, null, null);
        }
        finally
        {
            if (!ended)
            {
                await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            }
        }
    }

    // Multi-row INSERTs of one batch at a time (ADR-MDA-022); a database that takes one row per INSERT gets one.
    private async Task<Error?> InsertAsync(
        SessionHandle handle, PreparedTable table, IRowGenerator generator, int rows, Action<int> inserted, CancellationToken cancellationToken)
    {
        var editor = handle.Connector.DataEditor;
        var target = new DataEditTarget(table.ObjectId, table.AllColumns, []);
        var size = Math.Max(1, Math.Min(BatchRows, editor.MaxRowsPerInsert(table.Written.Count)));
        var batch = new List<IReadOnlyList<object?>>(size);
        var left = rows;
        while (left > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batch.Clear();
            while (batch.Count < size && batch.Count < left && generator.Next() is { } row)
            {
                batch.Add(row);
            }

            if (batch.Count == 0)
            {
                // Every combination of keys is taken: the table has all it can hold.
                break;
            }

            var built = editor.BuildInsertBatch(target, table.Written, batch);
            if (built.IsFailure)
            {
                return built.Error;
            }

            var run = await handle.Connector.QueryExecutor.ExecuteAsync(
                handle.Session, built.Value with { TimeoutSeconds = limits.DefaultCommandTimeoutSeconds }, null, cancellationToken);
            if (run.IsFailure)
            {
                return run.IsCancelled ? Error.Cancelled : run.Error;
            }

            if (run.Value.RowsAffected != batch.Count)
            {
                return new Error("generate.row_not_inserted", "The database did not insert exactly the rows sent.", ErrorCategory.Provider);
            }

            left -= batch.Count;
            inserted(batch.Count);
        }

        return null;
    }

    // Said only for a single key column the application numbered.
    private static string? KeyRange(PreparedTable table, long rows)
    {
        if (table.Schema.PrimaryKey is not { Columns.Count: 1 } primary)
        {
            return null;
        }

        var column = table.Recipe.Columns.FirstOrDefault(c => c.Column.Name == primary.Columns[0] && c.Unique
            && c.Generator is GeneratorIds.Integer or GeneratorIds.Sequence or GeneratorIds.Decimal);
        return column is null
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{column.FirstNumber}–{column.FirstNumber + rows - 1}");
    }

    // The columns the server named: leave them NULL, leave them out, or number them.
    private static List<GenerationSuggestion> Suggest(PreparedTable table, Error failure)
    {
        var suggestions = new List<GenerationSuggestion>();
        if (failure.Code == Error.Cancelled.Code)
        {
            return suggestions;
        }

        foreach (var column in table.Plan.Columns.Where(c => !c.IsIdentity && failure.Message.Contains(c.Name, StringComparison.OrdinalIgnoreCase)))
        {
            if (column.Nullable && column.NullPercent < 100)
            {
                suggestions.Add(new GenerationSuggestion(column.Name, null, 100));
            }
            else if (column.Generators.Contains(GeneratorIds.Skip) && column.Generator != GeneratorIds.Skip)
            {
                suggestions.Add(new GenerationSuggestion(column.Name, GeneratorIds.Skip, null));
            }
            else if (column.Generators.Contains(GeneratorIds.Sequence) && column.Generator != GeneratorIds.Sequence)
            {
                suggestions.Add(new GenerationSuggestion(column.Name, GeneratorIds.Sequence, null));
            }
        }

        return suggestions;
    }
}
