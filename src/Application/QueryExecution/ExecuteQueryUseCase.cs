using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Capabilities;
using MyDataAdministrator.Domain.Common;
using MyDataAdministrator.Domain.Queries;

namespace MyDataAdministrator.Application.QueryExecution;

/// <summary>
/// Runs a command on an open session (DADS §12.2): validates limits, enforces read-only
/// profiles, checks the capability, applies the timeout and materializes a bounded first page
/// of each result set while the session is still valid. SQL text and row values are never logged.
/// </summary>
/// <remarks>
/// Every execution is recorded in the SQL history (ADR-MDA-006), including commands blocked by a
/// read-only profile; a failure to record never changes the result. Not yet covered here: risk
/// confirmation for high-risk commands (Security Engine) and the local audit trail.
/// </remarks>
internal sealed partial class ExecuteQueryUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    QueryExecutionLimits limits,
    TimeProvider timeProvider,
    QueryHistoryRecorder historyRecorder,
    ILogger<ExecuteQueryUseCase> logger) : IExecuteQueryUseCase
{
    public async Task<Result<QueryExecutionSummaryDto>> ExecuteAsync(
        QueryExecutionRequest request,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var invalid = Validate(request);
        if (invalid is not null)
        {
            return invalid;
        }

        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (!handle.Capabilities.GetState(CapabilityKeys.QueryExecute).IsUsable())
        {
            return ApplicationErrors.CapabilityUnsupported(CapabilityKeys.QueryExecute);
        }

        var intent = classifier.Classify(handle.Context.ConnectorId.Value, request.Sql);
        var isReadOnlyIntent = intent == StatementIntent.Read;
        if (handle.Context.ReadOnly && !isReadOnlyIntent)
        {
            LogReadOnlyBlocked(logger, handle.Context.ConnectionId, intent);
            await historyRecorder.RecordAsync(
                handle.Context.ConnectionId, handle.Context.ConnectorId.Value, request.Sql,
                QueryOutcome.Blocked, 0, null, ApplicationErrors.ReadOnlyViolation.Code);
            return ApplicationErrors.ReadOnlyViolation;
        }

        if (!handle.Lifetime.TryBeginOperation(out var operation))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using var tracked = operation;
        using var userOrClosing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
        var operationId = OperationId.New();
        var timeoutSeconds = request.CommandTimeoutSeconds ?? limits.DefaultCommandTimeoutSeconds;
        var started = timeProvider.GetTimestamp();
        LogStarted(logger, operationId, handle.Context.ConnectorId.Value, handle.Session.Descriptor.SessionId, intent);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds), timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(userOrClosing.Token, timeout.Token);

        Result<QueryExecutionSummaryDto> outcome;
        try
        {
            var command = new DatabaseCommand(request.Sql, request.Parameters, timeoutSeconds, isReadOnlyIntent);
            var executed = await handle.Connector.QueryExecutor.ExecuteAsync(
                handle.Session, command, progress, linked.Token);

            if (executed.IsFailure)
            {
                outcome = executed.IsCancelled
                    ? CancelledOrTimedOut(operationId, started, userOrClosing.Token)
                    : Finish(operationId, started, executed.Error, rowsAffected: null, pages: []);
            }
            else
            {
                var pages = await ReadFirstPagesAsync(executed.Value.ResultSets, linked.Token);
                outcome = Finish(operationId, started, error: null, executed.Value.RowsAffected, pages);
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            outcome = CancelledOrTimedOut(operationId, started, userOrClosing.Token);
        }

        await RecordHistoryAsync(handle, request.Sql, outcome);
        return outcome;
    }

    private Task RecordHistoryAsync(SessionHandle handle, string sql, Result<QueryExecutionSummaryDto> outcome)
    {
        QueryOutcome kind;
        QueryExecutionSummaryDto? summary = null;
        if (outcome.IsFailure)
        {
            kind = QueryOutcome.Cancelled;
        }
        else
        {
            summary = outcome.Value;
            kind = summary.Succeeded ? QueryOutcome.Succeeded : QueryOutcome.Failed;
        }

        return historyRecorder.RecordAsync(
            handle.Context.ConnectionId,
            handle.Context.ConnectorId.Value,
            sql,
            kind,
            summary?.DurationMilliseconds ?? 0,
            summary?.RowsAffected,
            summary?.ErrorCode);
    }

    private Error? Validate(QueryExecutionRequest request)
    {
        if (request.SessionId == Guid.Empty)
        {
            return ApplicationErrors.InvalidIdentifier("session");
        }

        if (string.IsNullOrWhiteSpace(request.Sql))
        {
            return ApplicationErrors.SqlRequired;
        }

        if (request.Sql.Length > limits.MaxSqlLength)
        {
            return ApplicationErrors.SqlTooLong(limits.MaxSqlLength);
        }

        if (request.CommandTimeoutSeconds is { } seconds && (seconds < 1 || seconds > limits.MaxCommandTimeoutSeconds))
        {
            return ApplicationErrors.TimeoutOutOfRange(limits.MaxCommandTimeoutSeconds);
        }

        return null;
    }

    private async Task<IReadOnlyList<QueryResultPageDto>> ReadFirstPagesAsync(
        IReadOnlyList<QueryResultSet> resultSets,
        CancellationToken cancellationToken)
    {
        var pages = new List<QueryResultPageDto>(Math.Min(resultSets.Count, limits.MaxResultSets));
        foreach (var resultSet in resultSets.Take(limits.MaxResultSets))
        {
            var rows = new List<IReadOnlyList<object?>>();
            var hasMore = false;

            await foreach (var row in resultSet.Rows.WithCancellation(cancellationToken))
            {
                if (rows.Count == limits.MaxRowsPerPage)
                {
                    hasMore = true;
                    break;
                }

                rows.Add(row);
            }

            var columns = resultSet.Columns
                .Select(c => new QueryColumnDto(c.Name, c.ProviderType, c.IsNullable))
                .ToArray();
            pages.Add(new QueryResultPageDto(columns, rows, ContinuationToken: null, hasMore));
        }

        return pages;
    }

    private Result<QueryExecutionSummaryDto> CancelledOrTimedOut(
        OperationId operationId,
        long started,
        CancellationToken userToken)
    {
        if (userToken.IsCancellationRequested)
        {
            LogCancelled(logger, operationId);
            return Result<QueryExecutionSummaryDto>.Cancelled();
        }

        return Finish(operationId, started, ApplicationErrors.QueryTimeout, rowsAffected: null, pages: []);
    }

    private QueryExecutionSummaryDto Finish(
        OperationId operationId,
        long started,
        Error? error,
        long? rowsAffected,
        IReadOnlyList<QueryResultPageDto> pages)
    {
        var durationMs = (long)timeProvider.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            LogSucceeded(logger, operationId, durationMs, pages.Count);
        }
        else
        {
            LogFailed(logger, operationId, durationMs, error.Category, error.Code);
        }

        return new QueryExecutionSummaryDto(
            operationId.Value, error is null, durationMs, rowsAffected, error?.Code, error?.Message, pages);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Operation {OperationId} started (connector {ConnectorId}, session {SessionId}, intent {Intent})")]
    private static partial void LogStarted(
        ILogger logger, OperationId operationId, string connectorId, SessionId sessionId, StatementIntent intent);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Operation {OperationId} succeeded in {DurationMs} ms with {ResultSets} result set(s)")]
    private static partial void LogSucceeded(ILogger logger, OperationId operationId, long durationMs, int resultSets);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Operation {OperationId} failed in {DurationMs} ms: {Category} {ErrorCode}")]
    private static partial void LogFailed(
        ILogger logger, OperationId operationId, long durationMs, ErrorCategory category, string errorCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Operation {OperationId} cancelled by the user")]
    private static partial void LogCancelled(ILogger logger, OperationId operationId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Command blocked on read-only connection {ConnectionId} (intent {Intent})")]
    private static partial void LogReadOnlyBlocked(ILogger logger, ConnectionId connectionId, StatementIntent intent);
}
