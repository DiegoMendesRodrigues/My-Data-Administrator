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
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Migration;

namespace MyDataAdministrator.Application.Schema;

/// <summary>
/// Runs a synchronization (RF-MDA-043, ADR-MDA-026). The request carries no script: the structure of the database is read
/// again and the script is generated again here, and the token of the preview is tied to the hash of that script, so only
/// what the user saw can run (if the database changed meanwhile, the hash changes and the user confirms again). It always
/// asks for confirmation, a read-only connection blocks (and audits), a script with a step the dialect cannot do never runs.
/// One statement per step; with transactional DDL the steps run in one transaction and a failure undoes them all, otherwise
/// the run stops at the first failure and says what stays applied. The audit trail and the history keep the hash and the
/// counts, never the text.
/// </summary>
internal sealed class ExecuteSyncUseCase(
    ISessionManager sessions,
    ISchemaPlanner planner,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    IStatementRiskAnalyzer analyzer,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    MigrationRecorder migrationRecorder,
    TimeProvider timeProvider,
    QueryExecutionLimits limits) : IExecuteSyncUseCase
{
    private const string Operation = "schema.sync";

    public async Task<Result<SyncResultDto>> ExecuteAsync(SyncRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var prepared = await SyncSupport.PrepareAsync(handle, request, planner, classifier, splitter, dialects, analyzer, evaluator, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.IsCancelled ? Result<SyncResultDto>.Cancelled() : prepared.Error!;
        }

        var sync = prepared.Value;
        var statements = sync.Plan.Script.Statements;
        if (statements.Count == 0 && sync.Blocked != PreparedSync.Incompatible)
        {
            return new SyncResultDto(SyncStatus.NothingToDo, 0, 0, null, null, null, null);
        }

        if (sync.Blocked == PreparedSync.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, sync.Assessment, false, sync.Hash, statements.Count,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, Operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (sync.Blocked == PreparedSync.Incompatible)
        {
            return Error.Validation(PreparedSync.Incompatible, "The script has steps this database cannot run; nothing was run.");
        }

        if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, sync.Hash))
        {
            var ticket = confirmationTokens.Issue(request.SessionId, sync.Hash);
            var prompt = new ConfirmationRequestDto(
                ticket.Token, sync.Assessment.Target ?? string.Empty, StatementIntent.SchemaChange.ToString(), sync.Destructive,
                handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
            return new SyncResultDto(SyncStatus.ConfirmationRequired, statements.Count, 0, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var started = timeProvider.GetUtcNow();
        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var (status, applied, errorCode, message, failedStep) = await RunAsync(handle, statements, sync.Transactional, linked.Token);
            var cancelled = status == MigrationStatus.Cancelled;

            await migrationRecorder.RecordAsync(new MigrationRun(
                Guid.NewGuid(), handle.Context.ConnectionId, started, status, statements.Count, applied, sync.Destructive, sync.Hash, errorCode));
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.SchemaChange, sync.Assessment, true, sync.Hash, statements.Count,
                status == MigrationStatus.Applied ? AuditOutcome.Succeeded : cancelled ? AuditOutcome.Cancelled : AuditOutcome.Failed, errorCode, Operation));

            if (cancelled)
            {
                return Result<SyncResultDto>.Cancelled();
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

    private async Task<(MigrationStatus Status, int Applied, string? ErrorCode, string? Message, int? FailedStep)> RunAsync(
        SessionHandle handle, IReadOnlyList<SchemaScriptStatement> statements, bool transactional, CancellationToken cancellationToken)
    {
        if (transactional)
        {
            var begun = await handle.Session.BeginTransactionAsync(new TransactionOptions(null, false), cancellationToken);
            if (begun.IsFailure)
            {
                return begun.IsCancelled
                    ? (MigrationStatus.Cancelled, 0, null, null, null)
                    : (MigrationStatus.Failed, 0, begun.Error!.Code, begun.Error.Message, 1);
            }
        }

        var applied = 0;
        try
        {
            for (var i = 0; i < statements.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var command = new DatabaseCommand(statements[i].Text, new Dictionary<string, object?>(), limits.MaxCommandTimeoutSeconds, false);
                var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
                if (executed.IsFailure)
                {
                    if (executed.IsCancelled)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    return await FailAsync(handle, transactional, applied, i + 1, executed.Error!.Code, executed.Error.Message);
                }

                applied++;
            }

            if (transactional)
            {
                var committed = await handle.Session.CommitAsync(cancellationToken);
                if (committed.IsFailure)
                {
                    _ = await handle.Session.RollbackAsync(CancellationToken.None);
                    return (MigrationStatus.RolledBack, 0, committed.Error!.Code, committed.Error.Message, null);
                }
            }

            return (MigrationStatus.Applied, applied, null, null, null);
        }
        catch (OperationCanceledException)
        {
            if (transactional)
            {
                // The transaction may already be gone (a broken connection); the outcome is reported either way.
                _ = await handle.Session.RollbackAsync(CancellationToken.None);
                return (MigrationStatus.Cancelled, 0, null, null, null);
            }

            return (MigrationStatus.Cancelled, applied, null, null, null);
        }
        catch when (transactional)
        {
            // What a driver throws unexpectedly must not leave the session inside the transaction.
            _ = await handle.Session.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static async Task<(MigrationStatus Status, int Applied, string? ErrorCode, string? Message, int? FailedStep)> FailAsync(
        SessionHandle handle, bool transactional, int applied, int step, string code, string message)
    {
        if (transactional)
        {
            _ = await handle.Session.RollbackAsync(CancellationToken.None);
            return (MigrationStatus.RolledBack, 0, code, message, step);
        }

        return (applied > 0 ? MigrationStatus.PartiallyApplied : MigrationStatus.Failed, applied, code, message, step);
    }
}
