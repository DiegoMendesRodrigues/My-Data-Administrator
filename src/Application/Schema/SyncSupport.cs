using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Schema;

/// <summary>What the script of a synchronization is, how risky it is and whether it can run (RF-MDA-043, ADR-MDA-026).</summary>
/// <param name="Plan">Differences and the script.</param>
/// <param name="Hash">SHA-256 of the script, to which the confirmation is tied.</param>
/// <param name="Destructive">Whether any step removes something.</param>
/// <param name="Assessment">What the Security Engine decided.</param>
/// <param name="Transactional">Whether the dialect undoes a failed script as a whole.</param>
/// <param name="Blocked">Why it cannot run; null when it can.</param>
internal sealed record PreparedSync(SchemaPlan Plan, string Hash, bool Destructive, RiskAssessment Assessment, bool Transactional, string? Blocked)
{
    /// <summary>Blocked because the connection is read-only.</summary>
    public const string ReadOnly = "sync.read_only";

    /// <summary>Blocked because a step is something the dialect cannot do.</summary>
    public const string Incompatible = "sync.incompatible";
}

/// <summary>What the preview and the execution share: reading the current structure, the plan, its script, its risk and its hash.</summary>
internal static class SyncSupport
{
    /// <summary>Canonical hash of the script the user sees.</summary>
    public static string HashOf(IReadOnlyList<SchemaScriptStatement> statements) =>
        TextHash.Sha256(string.Join("\n;\n", statements.Select(s => s.Text)));

    /// <summary>
    /// Reads the structure of the session now (never a copy from before), compares it with the desired one and renders the
    /// script. The risk is the highest of the plan's own flags and of what the SQL engine finds in each statement, so the
    /// engine can only raise it (defense in depth).
    /// </summary>
    public static async Task<Result<PreparedSync>> PrepareAsync(
        SessionHandle handle,
        SyncRequest request,
        ISchemaPlanner planner,
        IStatementClassifier classifier,
        IStatementSplitter splitter,
        ISqlDialectRegistry dialects,
        IStatementRiskAnalyzer analyzer,
        IRiskEvaluator evaluator,
        CancellationToken cancellationToken)
    {
        if (!handle.Capabilities.GetState(CapabilityKeys.SchemaSync).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.SchemaSync);
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        Result<SchemaSnapshot> current;
        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                current = await handle.Connector.SchemaReader.ReadAsync(handle.Session, null, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<PreparedSync>.Cancelled();
            }
        }

        if (current.IsFailure)
        {
            return current.IsCancelled ? Result<PreparedSync>.Cancelled() : current.Error!;
        }

        var comparison = planner.Compare(request.Desired, current.Value, request.KeepExtraTables);
        var script = SchemaScripts.Render(handle.Connector, comparison.Plan.Changes, comparison.Plan.Notes, request.Desired.Dialect);
        if (script.IsFailure)
        {
            return script.Error!;
        }

        return Gate(handle, script.Value, comparison.Differences, classifier, splitter, dialects, analyzer, evaluator);
    }

    /// <summary>
    /// Types, defaults and checks of a model of the same dialect go into a script as they are, and the model may come from a
    /// file: each step has to stay one complete statement, and a change.
    /// </summary>
    public static Error? Check(string dialectKey, string dialect, string text, IStatementClassifier classifier, IStatementSplitter splitter)
    {
        var split = splitter.Split(dialect, text);
        if (!split.IsComplete || split.Statements.Count != 1)
        {
            return Error.Validation("sync.script_inconsistent", "A step of the generated script is not one complete statement; it was not run.");
        }

        return classifier.Classify(dialectKey, text) == StatementIntent.Read
            ? Error.Validation("sync.script_inconsistent", "The generated script is not a change; it was not run.")
            : null;
    }

    /// <summary>Everything after the script exists: each step is one change, its risk, what blocks it and its hash.</summary>
    public static Result<PreparedSync> Gate(
        SessionHandle handle,
        SchemaScript script,
        IReadOnlyList<SchemaDifference> found,
        IStatementClassifier classifier,
        IStatementSplitter splitter,
        ISqlDialectRegistry dialects,
        IStatementRiskAnalyzer analyzer,
        IRiskEvaluator evaluator)
    {
        var differences = new List<SchemaDifference>(found);
        differences.AddRange(script.Notes.Where(n => n.Blocking)
            .Select(n => new SchemaDifference(SchemaDifferenceClass.Incompatibility, n.Code, n.Target, n.Message, Destructive: false)));
        var plan = new SchemaPlan(differences, script);

        var dialectKey = handle.Context.DialectKey;
        var dialect = dialects.Resolve(dialectKey).Id;
        foreach (var statement in plan.Script.Statements)
        {
            if (Check(dialectKey, dialect, statement.Text, classifier, splitter) is { } refused)
            {
                return refused;
            }
        }

        var destructive = plan.Script.Statements.Any(s => s.Destructive)
            || plan.Script.Statements.Any(s => analyzer.Analyze(dialectKey, s.Text).Risk == StatementRisk.Destructive);
        var target = handle.Context.DatabaseOrCatalog ?? handle.Context.ConnectorId.Value;
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.SchemaChange,
            new SqlRiskFacts(destructive ? StatementRisk.Destructive : StatementRisk.None, target),
            handle.Context.Environment,
            handle.Context.ReadOnly));

        var blocked = handle.Context.ReadOnly || assessment.Decision == RiskDecision.Block
            ? PreparedSync.ReadOnly
            : plan.Script.HasBlockingNotes ? PreparedSync.Incompatible : null;
        var transactional = handle.Capabilities.GetState(CapabilityKeys.SchemaTransactionalDdl).IsUsable();
        return new PreparedSync(plan, HashOf(plan.Script.Statements), destructive, assessment, transactional, blocked);
    }

    /// <summary>Runs a confirmed script and records how it ended in the history and in the audit trail (hash and counts, never the text).</summary>
    public static async Task<Result<SyncResultDto>> ApplyAsync(
        SessionHandle handle,
        PreparedSync sync,
        string operation,
        AuditRecorder auditRecorder,
        MigrationRecorder migrationRecorder,
        TimeProvider timeProvider,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var statements = sync.Plan.Script.Statements;
        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var started = timeProvider.GetUtcNow();
        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var (status, applied, errorCode, message, failedStep) = await SchemaScriptRunner.RunAsync(handle, statements, sync.Transactional, timeoutSeconds, linked.Token);
            var cancelled = status == MigrationStatus.Cancelled;

            await migrationRecorder.RecordAsync(new MigrationRun(
                Guid.NewGuid(), handle.Context.ConnectionId, started, status, statements.Count, applied, sync.Destructive, sync.Hash, errorCode));
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, sync.Assessment, true, sync.Hash, statements.Count,
                status == MigrationStatus.Applied ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, errorCode, operation));

            if (cancelled)
            {
                return Result<SyncResultDto>.Cancelled();
            }

            // Neither applied nor undone can be claimed: the answer of the commit was lost.
            if (errorCode == SessionTransactions.CommitUnknown)
            {
                return new Error(errorCode, message!, ErrorCategory.Network);
            }

            var syncStatus = status switch
            {
                MigrationStatus.Applied => SyncStatus.Applied,
                MigrationStatus.RolledBack => SyncStatus.RolledBack,
                MigrationStatus.PartiallyApplied => SyncStatus.PartiallyApplied,
                _ => SyncStatus.Failed,
            };
            return new SyncResultDto(syncStatus, statements.Count, applied, errorCode, message, failedStep, null);
        }
    }
}
