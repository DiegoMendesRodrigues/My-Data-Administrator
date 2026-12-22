using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Persistence;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Admin;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>
/// Backup and restore (RF-MDA-054, ADR-MDA-046): the connector builds the commands, this runs them one by one on the session after a
/// confirmation tied to the hash of the whole script and the path. A read-only profile is refused and audited; both
/// operations are audited as <c>backup.run</c> / <c>backup.restore</c> with the hash and no text; the history keeps the path, never the text.
/// </summary>
internal sealed class BackupUseCases(
    ISessionManager sessions,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    IBackupRunRepository runs,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IBackupUseCases
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(365);
    internal const int MaxEntries = 1_000;

    public async Task<Result<BackupPreviewDto>> PreviewAsync(BackupPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prepared = await PrepareAsync(request.SessionId, request.Kind, request.Path, cancellationToken);
        return prepared.IsFailure
            ? prepared.Error!
            : new BackupPreviewDto(prepared.Value.Script.All.Select(c => c.Text).ToArray(), prepared.Value.Provider.PathIsOnServer, request.Kind == BackupKinds.Restore);
    }

    public async Task<Result<BackupResultDto>> RunAsync(BackupRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        var operation = request.Kind == BackupKinds.Restore ? "backup.restore" : "backup.run";
        var prepared = await PrepareAsync(request.SessionId, request.Kind, request.Path, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error!;
        }

        var script = prepared.Value.Script;
        var hash = AdminSupport.HashOf(string.Join("\n", script.All.Select(c => c.Text)) + "\n" + request.Kind);
        var destructive = request.Kind == BackupKinds.Restore;
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.Administrative,
            new SqlRiskFacts(destructive ? StatementRisk.Destructive : StatementRisk.None, null),
            handle.Context.Environment,
            handle.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, false, hash, 1,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, operation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash))
            {
                var ticket = confirmationTokens.Issue(request.SessionId, hash);
                var prompt = new ConfirmationRequestDto(
                    ticket.Token, request.Path, StatementIntent.Administrative.ToString(), destructive,
                    handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
                return new BackupResultDto(false, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, null, prompt);
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var started = timeProvider.GetUtcNow();
            var clock = Stopwatch.StartNew();
            var attempted = false;
            Result<BackupResultDto> outcome;
            try
            {
                outcome = await ExecuteAsync(handle, script, attempted: () => attempted = true, linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                outcome = Result<BackupResultDto>.Cancelled();
            }
            finally
            {
                // The cleanup always goes, even when the main command failed or was cancelled (for example, back to multi-user).
                if (attempted)
                {
                    foreach (var after in script.After)
                    {
                        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                        try
                        {
                            await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, after with { TimeoutSeconds = 30 }, null, cleanup.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            // The session is closing.
                        }
                    }
                }
            }

            clock.Stop();
            var (auditOutcome, historyOutcome, code, verified) = outcome.IsFailure
                ? (AuditOutcome.Cancelled, "cancelled", (string?)null, (bool?)null)
                : outcome.Value.Done
                    ? (AuditOutcome.Succeeded, "succeeded", null, outcome.Value.Verified)
                    : (AuditOutcome.Failed, "failed", outcome.Value.ErrorCode, outcome.Value.Verified);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, true, hash, script.All.Count(), auditOutcome, code, operation));
            await runs.AddAsync(new BackupRun(0, handle.Context.ConnectionId, request.Kind, request.Path, historyOutcome, verified, code, started, clock.ElapsedMilliseconds), CancellationToken.None);
            await runs.PurgeAsync(timeProvider.GetUtcNow() - Retention, MaxEntries, CancellationToken.None);
            return outcome;
        }
    }

    public async Task<Result<IReadOnlyList<BackupRunDto>>> ListRunsAsync(Guid? connectionId, CancellationToken cancellationToken)
    {
        var listed = await runs.ListAsync(connectionId is { } id ? new ConnectionId(id) : null, 200, cancellationToken);
        return listed.IsFailure
            ? listed.Error!
            : listed.Value.Select(r => new BackupRunDto(r.ConnectionId.Value, r.Kind, r.Path, r.Outcome, r.Verified, r.ErrorCode, r.StartedAtUtc, r.DurationMilliseconds)).ToArray();
    }

    private async Task<Result<BackupResultDto>> ExecuteAsync(SessionHandle handle, BackupScript script, Action attempted, CancellationToken cancellationToken)
    {
        var executor = handle.Connector.QueryExecutor;
        foreach (var before in script.Before)
        {
            attempted();
            var prepared = await executor.ExecuteAsync(handle.Session, before with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds }, null, cancellationToken);
            if (prepared.IsFailure)
            {
                return prepared.IsCancelled ? Result<BackupResultDto>.Cancelled() : new BackupResultDto(false, prepared.Error!.Code, prepared.Error.Message, null, null);
            }
        }

        attempted();
        var main = await executor.ExecuteAsync(handle.Session, script.Main with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds }, null, cancellationToken);
        if (main.IsFailure)
        {
            return main.IsCancelled ? Result<BackupResultDto>.Cancelled() : new BackupResultDto(false, main.Error!.Code, main.Error.Message, null, null);
        }

        if (script.Verify is null)
        {
            return new BackupResultDto(true, null, null, null, null);
        }

        var verify = await executor.ExecuteAsync(handle.Session, script.Verify with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds }, null, cancellationToken);
        return verify.IsSuccess
            ? new BackupResultDto(true, null, null, true, null)
            : verify.IsCancelled
                ? Result<BackupResultDto>.Cancelled()
                : new BackupResultDto(false, "backup.verify_failed", verify.Error!.Message, false, null);
    }

    private async Task<Result<(IBackupProvider Provider, BackupScript Script)>> PrepareAsync(Guid sessionId, string kind, string path, CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Backup is not { } provider)
        {
            return Error.Unsupported("backup.unsupported", "This connector has no backup with the server's own commands.");
        }

        if (kind is not (BackupKinds.Backup or BackupKinds.Restore))
        {
            return Error.Validation("backup.kind_invalid", "The operation must be backup or restore.");
        }

        string? database = null;
        if (provider.BuildCurrentDatabaseCommand() is { } nameCommand)
        {
            if (!handle.Lifetime.TryBeginOperation(out var lifetime))
            {
                return ApplicationErrors.SessionNotFound;
            }

            using (lifetime)
            {
                var rows = await MonitoringUseCases.ReadRowsAsync(handle, nameCommand, cancellationToken);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<(IBackupProvider, BackupScript)>.Cancelled() : rows.Error!;
                }

                database = rows.Value.Count > 0 ? MonitoringUseCases.Text(rows.Value[0], "database_name") : null;
            }
        }

        var script = kind == BackupKinds.Backup ? provider.BuildBackup(database, path) : provider.BuildRestore(database, path);
        return script.IsFailure ? script.Error! : (provider, script.Value);
    }
}
