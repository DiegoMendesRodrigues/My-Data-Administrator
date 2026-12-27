using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Admin;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.QueryExecution;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Connections;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>
/// Sessions, locks and ending a session (RF-MDA-050, ADR-MDA-042). The reads never touch the SQL history; they ask the server's
/// own views and say where the data comes from and how it was measured. Ending a session is a destructive command: it always
/// asks for confirmation (token tied to the command), is refused on a read-only profile and on the session that is looking,
/// and is audited as <c>monitor.kill_session</c> with the hash of the command and no text.
/// </summary>
internal sealed class MonitoringUseCases(
    ISessionManager sessions,
    IRiskEvaluator evaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    QueryExecutionLimits limits,
    TimeProvider timeProvider) : IMonitoringUseCases
{
    private const string KillOperation = "monitor.kill_session";
    private const int MaxLockRows = 500;

    public Task<Result<SessionsSnapshotDto>> ListSessionsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        ReadAsync(
            sessionId,
            provider => provider.BuildSessionsCommand(),
            (rows, origin) => new SessionsSnapshotDto(rows.Select(MapSession).ToArray(), origin, MonitorGranularity.Instantaneous, timeProvider.GetUtcNow()),
            ["session_id"],
            cancellationToken);

    public async Task<Result<LocksSnapshotDto>> ListLocksAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var main = await ReadAsync(
            sessionId,
            provider => provider.BuildLocksCommand(),
            (rows, origin) => new LocksSnapshotDto(rows.Select(MapLock).ToArray(), origin, MonitorGranularity.Instantaneous, timeProvider.GetUtcNow()),
            ["blocked_id", "blocking_id"],
            cancellationToken);
        if (main.IsFailure || !sessions.TryGet(new SessionId(sessionId), out var handle)
            || handle.Connector.Monitoring?.BuildExtraLocksCommand() is null)
        {
            return main;
        }

        var extra = await ReadAsync(
            sessionId,
            provider => provider.BuildExtraLocksCommand()!,
            (rows, _) => rows,
            ["blocked_id", "blocking_id"],
            cancellationToken);
        if (extra.IsCancelled)
        {
            return Result<LocksSnapshotDto>.Cancelled();
        }

        var notices = new List<string>();
        var locks = main.Value.Locks.ToList();
        if (locks.Count >= MaxLockRows)
        {
            notices.Add("truncated");
        }

        if (extra.IsFailure)
        {
            notices.Add("extra_failed");
        }
        else
        {
            notices.AddRange(extra.Value.Select(r => Text(r, "notice")).OfType<string>());
            locks.AddRange(extra.Value.Select(MapLock).Where(
                l => l.BlockedId.Length > 0 && !locks.Any(k => k.BlockedId == l.BlockedId && k.BlockingId == l.BlockingId)).ToArray());
        }

        return main.Value with { Locks = locks, Notices = notices };
    }

    public async Task<Result<KillSessionResultDto>> KillSessionAsync(KillSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider)
        {
            return Error.Unsupported("monitor.unsupported", "This connector has no session view.");
        }

        var built = provider.BuildKillCommand(request.TargetSessionId);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var command = built.Value;
        var hash = AdminSupport.HashOf(command.Text);
        var assessment = evaluator.Evaluate(new RiskRequest(
            StatementIntent.Administrative,
            new SqlRiskFacts(StatementRisk.Destructive, request.TargetSessionId),
            handle.Context.Environment,
            handle.Context.ReadOnly));
        if (assessment.Decision == RiskDecision.Block || handle.Context.ReadOnly)
        {
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, false, hash, 1,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code, KillOperation));
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (handle.Transaction.IsOpen)
        {
            return ApplicationErrors.TransactionOpen;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                // The session that looks cannot end itself: that would cut the connection of the application.
                var own = await ReadRowsAsync(handle, provider.BuildSessionsCommand(), linked.Token);
                if (own.IsFailure)
                {
                    return own.IsCancelled ? Result<KillSessionResultDto>.Cancelled() : own.Error!;
                }

                if (own.Value.Select(MapSession).Any(s => s.IsCurrent && s.Id == request.TargetSessionId))
                {
                    return Error.Validation("monitor.own_session", "This is the session the application uses; it cannot be ended here.");
                }

                // Always confirmed, even in development: ending a session cuts someone's work.
                if (request.ConfirmationToken is null || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, hash))
                {
                    var ticket = confirmationTokens.Issue(request.SessionId, hash);
                    var prompt = new ConfirmationRequestDto(
                        ticket.Token, request.TargetSessionId, StatementIntent.Administrative.ToString(), true,
                        handle.Context.Environment == EnvironmentKind.Production, ticket.ExpiresAtUtc);
                    return new KillSessionResultDto(false, ApplicationErrors.ConfirmationRequired.Code, ApplicationErrors.ConfirmationRequired.Message, prompt);
                }

                var run = await handle.Connector.QueryExecutor.ExecuteAsync(
                    handle.Session, command with { TimeoutSeconds = limits.MaxCommandTimeoutSeconds }, null, linked.Token);
                Result<KillSessionResultDto> outcome = run.IsSuccess
                    ? new KillSessionResultDto(true, null, null, null)
                    : run.IsCancelled
                        ? Result<KillSessionResultDto>.Cancelled()
                        : new KillSessionResultDto(false, run.Error!.Code, run.Error.Message, null);
                var (auditOutcome, errorCode) = outcome.IsFailure
                    ? (AuditOutcome.Cancelled, (string?)null)
                    : outcome.Value.Done ? (AuditOutcome.Succeeded, null) : (AuditOutcome.Failed, outcome.Value.ErrorCode);
                await auditRecorder.RecordAsync(new AuditEntry(
                    handle.Context, Guid.NewGuid(), StatementIntent.Administrative, assessment, true, hash, 1, auditOutcome, errorCode, KillOperation));
                return outcome;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<KillSessionResultDto>.Cancelled();
            }
        }
    }

    private async Task<Result<T>> ReadAsync<T>(
        Guid sessionId,
        Func<IMonitoringProvider, DatabaseCommand> build,
        Func<IReadOnlyList<Dictionary<string, object?>>, string, T> map,
        string[] requiredColumns,
        CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider)
        {
            return Error.Unsupported("monitor.unsupported", "This connector has no session view.");
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            try
            {
                var rows = await ReadRowsAsync(handle, build(provider), linked.Token);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<T>.Cancelled() : rows.Error!;
                }

                if (rows.Value.Count > 0 && requiredColumns.Any(c => !rows.Value[0].ContainsKey(c)))
                {
                    return Error.Validation("monitor.columns_missing", "The server's answer does not have the expected columns.");
                }

                return map(rows.Value, provider.Origin);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<T>.Cancelled();
            }
        }
    }

    internal static async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> ReadRowsAsync(
        SessionHandle handle, DatabaseCommand command, CancellationToken cancellationToken)
    {
        var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        if (run.IsFailure)
        {
            return run.IsCancelled ? Result<IReadOnlyList<Dictionary<string, object?>>>.Cancelled() : run.Error!;
        }

        var rows = new List<Dictionary<string, object?>>();
        if (run.Value.ResultSets.Count > 0)
        {
            var set = run.Value.ResultSets[0];
            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                var map = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < set.Columns.Count && i < row.Count; i++)
                {
                    map[set.Columns[i].Name] = row[i];
                }

                rows.Add(map);
            }
        }

        return rows;
    }

    private static SessionInfoDto MapSession(Dictionary<string, object?> row) => new(
        Text(row, "session_id") ?? string.Empty,
        Text(row, "user_name"),
        Text(row, "database_name"),
        Text(row, "client_host"),
        Text(row, "state"),
        Number(row, "duration_seconds"),
        Text(row, "wait_event") is { Length: > 0 } wait ? wait : null,
        Text(row, "query_text"),
        Number(row, "is_current") == 1);

    private static LockInfoDto MapLock(Dictionary<string, object?> row) => new(
        Text(row, "blocked_id") ?? string.Empty,
        Text(row, "blocking_id") ?? string.Empty,
        Number(row, "wait_seconds"),
        Text(row, "lock_mode"),
        Text(row, "object_name"),
        Text(row, "blocked_query"))
    {
        WaitEstimated = Number(row, "wait_estimated") == 1,
        BlockedUser = Text(row, "blocked_user"),
        BlockerUser = Text(row, "blocker_user"),
        BlockerState = Text(row, "blocker_state"),
        BlockerOpenTransaction = Number(row, "blocker_open_tx") > 0,
        BlockerQuery = Text(row, "blocker_query"),
    };

    internal static string? Text(Dictionary<string, object?> row, string name) =>
        row.TryGetValue(name, out var value) && value is not null and not DBNull ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

    internal static long? Number(Dictionary<string, object?> row, string name)
    {
        if (!row.TryGetValue(name, out var value) || value is null or DBNull)
        {
            return null;
        }

        try
        {
            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }
}
