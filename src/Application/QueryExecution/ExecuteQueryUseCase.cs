using Microsoft.Extensions.Logging;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Security;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Audit;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Application.History;
using MyDataAdministrator.Application.Transactions;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Audit;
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
/// read-only profile; a failure to record never changes the result. The Security Engine decides before anything
/// runs (ADR-MDA-015): a command that needs confirmation comes back as <c>query.confirmation_required</c> with a
/// single-use token, and the same request sent again with that token runs. Operations that are not reads, and
/// the blocked ones, go to the audit trail without their text (ADR-MDA-016).
/// </remarks>
internal sealed partial class ExecuteQueryUseCase(
    ISessionManager sessions,
    IStatementClassifier classifier,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    QueryExecutionLimits limits,
    TimeProvider timeProvider,
    QueryHistoryRecorder historyRecorder,
    IStatementRiskAnalyzer riskAnalyzer,
    IRiskEvaluator riskEvaluator,
    IConfirmationTokens confirmationTokens,
    AuditRecorder auditRecorder,
    ISqlParameterService parameterService,
    ITransactionControlDetector transactionControl,
    TransactionAudit transactionAudit,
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

        // The variables are written in first, so what is split, classified and judged is what the server receives. The
        // history and the audit keep the text as typed, which has their names and no values (ADR-MDA-067).
        var dialectId = dialects.Resolve(handle.Context.DialectKey).Id;
        var typed = request.Sql;
        if (request.Variables is { Count: > 0 } variables)
        {
            request = request with { Sql = parameterService.Substitute(dialectId, typed, variables) };
            if (Validate(request) is { } tooLong)
            {
                return tooLong;
            }
        }

        // Classifying the whole text first means a read-only profile never runs part of a script.
        var split = splitter.Split(dialectId, request.Sql);
        var statementCount = split.Statements.Count;
        if (split.HasBatchRepeat)
        {
            return ApplicationErrors.BatchRepeatUnsupported;
        }

        var connectorId = handle.Context.ConnectorId.Value;
        var dialectKey = handle.Context.DialectKey;
        if (request.Parameters.Count > 0 && !handle.Connector.Descriptor.NamedParameters)
        {
            return ApplicationErrors.ParametersUnsupported;
        }

        var intent = classifier.Classify(dialectKey, request.Sql);
        var isReadOnlyIntent = intent == StatementIntent.Read;
        if (request.RequireRead && !isReadOnlyIntent)
        {
            return ApplicationErrors.NotARead;
        }

        var facts = riskAnalyzer.Analyze(dialectKey, request.Sql);
        var assessment = riskEvaluator.Evaluate(new RiskRequest(intent, facts, handle.Context.Environment, handle.Context.ReadOnly));
        var sqlHash = TextHash.Sha256(typed);
        var confirmationHash = TextHash.Sha256(request.Sql + Canonical(request.Parameters));

        if (assessment.Decision == RiskDecision.Block)
        {
            LogReadOnlyBlocked(logger, handle.Context.ConnectionId, intent);
            await historyRecorder.RecordAsync(
                handle.Context.ConnectionId, connectorId, typed, statementCount,
                QueryOutcome.Blocked, 0, null, ApplicationErrors.ReadOnlyViolation.Code);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, Guid.NewGuid(), intent, assessment, false, sqlHash, statementCount,
                AuditOutcome.Blocked, ApplicationErrors.ReadOnlyViolation.Code));
            return ApplicationErrors.ReadOnlyViolation;
        }

        var manual = handle.Transaction.Manual;
        if (manual && split.Statements.Any(s =>
                transactionControl.Detect(dialectKey, request.Sql.Substring(s.Start, s.Length)) != TransactionEffect.None))
        {
            return ApplicationErrors.TransactionControlRefused;
        }

        // A schema change on a server without transactional DDL commits what is pending: said before, never found out after.
        var implicitCommit = manual && ChangesSchema(intent) && !TransactionalDdl(handle)
            && CommitsPendingWork(dialectKey, request.Sql, split, handle.Transaction.IsOpen);

        var confirmed = false;
        if (assessment.Decision == RiskDecision.Confirm || implicitCommit)
        {
            if (request.ConfirmationToken is null
                || !confirmationTokens.TryConsume(request.ConfirmationToken, request.SessionId, confirmationHash))
            {
                return ConfirmationRequired(request, handle, intent, facts, assessment, confirmationHash, implicitCommit);
            }

            confirmed = true;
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

        Result<QueryExecutionSummaryDto> outcome;
        try
        {
            outcome = await RunStatementsAsync(
                handle, request, split, isReadOnlyIntent, timeoutSeconds, operationId, started, progress,
                userOrClosing.Token);
        }
        catch (OperationCanceledException) when (userOrClosing.IsCancellationRequested)
        {
            LogCancelled(logger, operationId);
            outcome = Result<QueryExecutionSummaryDto>.Cancelled();
        }

        if (handle.Session is IReconnectableSession reconnectable && reconnectable.ConsumeReconnected() && outcome.IsSuccess)
        {
            outcome = outcome.Value with { Reconnected = true };
        }

        await RecordHistoryAsync(handle, typed, statementCount, outcome);
        if (AuditRecorder.ShouldAudit(intent, assessment))
        {
            var (auditOutcome, errorCode) = outcome.IsFailure
                ? (AuditOutcome.Cancelled, (string?)null)
                : outcome.Value.Succeeded ? (AuditOutcome.Succeeded, null) : (AuditOutcome.Failed, outcome.Value.ErrorCode);
            await auditRecorder.RecordAsync(new AuditEntry(
                handle.Context, operationId.Value, intent, assessment, confirmed, sqlHash, statementCount, auditOutcome, errorCode));
        }

        return outcome;
    }

    private Result<QueryExecutionSummaryDto> ConfirmationRequired(
        QueryExecutionRequest request,
        SessionHandle handle,
        StatementIntent intent,
        SqlRiskFacts facts,
        RiskAssessment assessment,
        string sqlHash,
        bool implicitCommit)
    {
        var ticket = confirmationTokens.Issue(request.SessionId, sqlHash);
        var confirmation = new ConfirmationRequestDto(
            ticket.Token, assessment.Target, intent.ToString(), facts.Risk == StatementRisk.Destructive,
            handle.Context.Environment == Domain.Connections.EnvironmentKind.Production, ticket.ExpiresAtUtc)
        {
            ImplicitCommit = implicitCommit,
        };
        return new QueryExecutionSummaryDto(
            OperationId.New().Value, false, 0, null, ApplicationErrors.ConfirmationRequired.Code,
            ApplicationErrors.ConfirmationRequired.Message, [], [], confirmation);
    }

    /// <summary>
    /// Runs the statements one by one on the same session, each with its own timeout. The script stops at
    /// the first failure and no transaction is opened implicitly: statements that already ran stay applied.
    /// </summary>
    private async Task<Result<QueryExecutionSummaryDto>> RunStatementsAsync(
        SessionHandle handle,
        QueryExecutionRequest request,
        SqlSplitResult split,
        bool readOnly,
        int timeoutSeconds,
        OperationId operationId,
        long started,
        IProgress<OperationProgress>? progress,
        CancellationToken userToken)
    {
        // Text the splitter found nothing in (only comments, say) still goes to the server as one command.
        IReadOnlyList<SqlStatementSpan> spans = split.Statements.Count > 0
            ? split.Statements
            : [new SqlStatementSpan(0, request.Sql.Length, request.Sql.Length)];

        var results = new List<StatementResultDto>(spans.Count);
        var pages = new List<QueryResultPageDto>();
        long? totalAffected = null;
        Error? failure = null;

        for (var i = 0; i < spans.Count; i++)
        {
            userToken.ThrowIfCancellationRequested();
            var span = spans[i];

            // The server ended the manual transaction since the last statement: running now would write outside of any transaction.
            if (handle.Transaction.IsOpen && !handle.Session.InTransaction)
            {
                failure = await FollowTransactionAsync(handle, StatementIntent.Read, null) ?? ApplicationErrors.TransactionLost;
                results.Add(new StatementResultDto(i, span.Start, span.Length, false, 0, null, failure.Code, failure.Message, []));
                break;
            }

            var statementStarted = timeProvider.GetTimestamp();
            var bound = parameterService.Bind(
                dialects.Resolve(handle.Context.DialectKey).Id, request.Sql.Substring(span.Start, span.Length), request.Parameters);
            var used = bound.Names.ToDictionary(n => n, n => request.Parameters[n], StringComparer.Ordinal);
            var command = new DatabaseCommand(bound.Text, used, timeoutSeconds, readOnly)
            {
                TransactionEffect = transactionControl.Detect(handle.Context.DialectKey, bound.Text),
            };

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds), timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(userToken, timeout.Token);

            IReadOnlyList<QueryResultPageDto> statementPages = [];
            long? affected = null;
            Error? error = null;
            var cancelled = false;
            var statementIntent = handle.Transaction.Manual
                ? classifier.Classify(handle.Context.DialectKey, bound.Text)
                : StatementIntent.Read;
            if (statementIntent != StatementIntent.Read && !handle.Transaction.IsOpen)
            {
                var begun = await handle.Session.BeginTransactionAsync(
                    new TransactionOptions(handle.Transaction.IsolationLevel, false), userToken);
                if (begun.IsFailure)
                {
                    error = begun.IsCancelled ? Error.Cancelled : begun.Error;
                    results.Add(new StatementResultDto(i, span.Start, span.Length, false, 0, null, error.Code, error.Message, []));
                    failure = error;
                    break;
                }

                handle.Transaction.Opened(timeProvider.GetUtcNow());
            }

            try
            {
                var executed = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, progress, linked.Token);
                if (executed.IsFailure)
                {
                    cancelled = executed.IsCancelled && userToken.IsCancellationRequested;

                    // The connectors report a timeout as a cancellation; the statements that already ran stay in the summary.
                    error = executed.IsCancelled ? ApplicationErrors.QueryTimeout : executed.Error;
                }
                else
                {
                    statementPages = await ReadFirstPagesAsync(executed.Value.ResultSets, limits.MaxResultSets - pages.Count, request.MaxRows, linked.Token);
                    affected = executed.Value.RowsAffected;
                }
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested && !userToken.IsCancellationRequested)
            {
                error = ApplicationErrors.QueryTimeout;
            }
            catch (OperationCanceledException) when (userToken.IsCancellationRequested)
            {
                cancelled = true;
            }

            // Also after a cancellation: it may have ended the transaction on the server.
            if (handle.Transaction.IsOpen)
            {
                error = await FollowTransactionAsync(handle, statementIntent, cancelled ? Error.Cancelled : error);
            }

            if (cancelled)
            {
                LogCancelled(logger, operationId);
                return Result<QueryExecutionSummaryDto>.Cancelled();
            }

            pages.AddRange(statementPages);
            if (affected is { } a)
            {
                totalAffected = (totalAffected ?? 0) + a;
            }

            results.Add(new StatementResultDto(
                i, span.Start, span.Length, error is null,
                (long)timeProvider.GetElapsedTime(statementStarted).TotalMilliseconds,
                affected, error?.Code, error?.Message, statementPages));

            if (error is not null)
            {
                failure = error;
                break;
            }
        }

        return Finish(operationId, started, failure, totalAffected, pages, results);
    }

    // What the statement left of the manual transaction.
    private async Task<Error?> FollowTransactionAsync(SessionHandle handle, StatementIntent intent, Error? error)
    {
        if (!handle.Session.InTransaction)
        {
            await transactionAudit.RecordAsync(handle, TransactionAudit.Lost, AuditOutcome.Failed, error?.Code);
            handle.Transaction.Closed();

            // Clears what the session still holds; there is nothing left to undo.
            await SessionTransactions.RollbackQuietlyAsync(handle.Session);
            return error ?? ApplicationErrors.TransactionLost;
        }

        if (intent == StatementIntent.Read)
        {
            return error;
        }

        handle.Transaction.Ran();

        // The server committed by itself, also when the change failed: the transaction object is ended to match it.
        if (ChangesSchema(intent) && !TransactionalDdl(handle))
        {
            var committed = await SessionTransactions.CommitAsync(handle.Session, CancellationToken.None);
            await transactionAudit.RecordAsync(
                handle, TransactionAudit.Commit, committed is null ? AuditOutcome.Succeeded : AuditOutcome.Failed, committed?.Code);
            handle.Transaction.Closed();
        }

        return error;
    }

    // Whether a schema change of the script finds something pending: what was open before it, or what the script itself wrote.
    private bool CommitsPendingWork(string connectorId, string sql, SqlSplitResult split, bool pending)
    {
        foreach (var span in split.Statements)
        {
            var intent = classifier.Classify(connectorId, sql.Substring(span.Start, span.Length));
            if (ChangesSchema(intent))
            {
                if (pending)
                {
                    return true;
                }
            }
            else
            {
                pending |= intent != StatementIntent.Read;
            }
        }

        return false;
    }

    private static bool ChangesSchema(StatementIntent intent) =>
        intent is StatementIntent.SchemaChange or StatementIntent.Administrative;

    private static bool TransactionalDdl(SessionHandle handle) =>
        handle.Capabilities.GetState(CapabilityKeys.SchemaTransactionalDdl).IsUsable();

    private Task RecordHistoryAsync(SessionHandle handle, string sql, int statementCount, Result<QueryExecutionSummaryDto> outcome)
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
            statementCount,
            kind,
            summary?.DurationMilliseconds ?? 0,
            summary?.RowsAffected,
            summary?.ErrorCode);
    }

    // The values are part of what the user confirmed: another value asks again.
    private static string Canonical(IReadOnlyDictionary<string, object?> parameters) =>
        string.Concat(parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
            "\0" + p.Key + "\0" + (p.Value?.GetType().Name ?? "null") + "\0" + Convert.ToString(p.Value, System.Globalization.CultureInfo.InvariantCulture)));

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

        if (request.MaxRows is < 1)
        {
            return ApplicationErrors.RowsOutOfRange;
        }

        return null;
    }

    private async Task<IReadOnlyList<QueryResultPageDto>> ReadFirstPagesAsync(
        IReadOnlyList<QueryResultSet> resultSets,
        int room,
        int? maxRows,
        CancellationToken cancellationToken)
    {
        room = Math.Max(0, room);
        var limit = Math.Min(maxRows ?? limits.MaxRowsPerPage, limits.MaxRowsPerPage);
        var pages = new List<QueryResultPageDto>(Math.Min(resultSets.Count, room));
        foreach (var resultSet in resultSets.Take(room))
        {
            var rows = new List<IReadOnlyList<object?>>();
            var hasMore = false;

            await foreach (var row in resultSet.Rows.WithCancellation(cancellationToken))
            {
                if (rows.Count == limit)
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

    private QueryExecutionSummaryDto Finish(
        OperationId operationId,
        long started,
        Error? error,
        long? rowsAffected,
        IReadOnlyList<QueryResultPageDto> pages,
        IReadOnlyList<StatementResultDto> statements)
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
            operationId.Value, error is null, durationMs, rowsAffected, error?.Code, error?.Message, pages, statements);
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
