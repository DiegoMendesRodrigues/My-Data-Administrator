using System.Globalization;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sessions;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Common;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Common;

namespace MyDataAdministrator.Application.Monitoring;

/// <summary>
/// Costly statements, plans and index findings (RF-MDA-052, ADR-MDA-044). The plan is built by the connector without
/// <c>ANALYZE</c>, so the statement is never run; exactly one statement is accepted, and the plan-mode cleanup is always sent.
/// Texts that come from the server are shown, never logged, audited or put in the SQL history.
/// </summary>
internal sealed class QueryAnalysisUseCases(
    ISessionManager sessions,
    IStatementSplitter splitter,
    ISqlDialectRegistry dialects,
    TimeProvider timeProvider) : IQueryAnalysisUseCases
{
    private const int MaxStatementLength = 20_000;
    private const int MaxPlanLines = 5_000;

    public Task<Result<TopQueriesDto>> ListTopQueriesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        ReadAsync(
            sessionId,
            provider => provider.BuildTopQueriesCommand(),
            (rows, origin) => new TopQueriesDto(
                rows.Select(r => new TopQueryDto(
                    MonitoringUseCases.Text(r, "query_text") ?? string.Empty,
                    MonitoringUseCases.Number(r, "calls"),
                    Double(r, "total_ms"),
                    Double(r, "mean_ms"),
                    MonitoringUseCases.Number(r, "row_count"))).ToArray(),
                origin, MonitorGranularity.Cumulative, timeProvider.GetUtcNow()),
            cancellationToken);

    public Task<Result<IndexFindingsDto>> ListIndexFindingsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        ReadAsync(
            sessionId,
            provider => provider.BuildIndexFindingsCommand(),
            (rows, origin) => new IndexFindingsDto(
                rows.Select(r => new IndexFindingDto(
                    MonitoringUseCases.Text(r, "kind") ?? "unused",
                    MonitoringUseCases.Text(r, "object_name") ?? string.Empty,
                    MonitoringUseCases.Text(r, "detail"),
                    Double(r, "evidence"))).ToArray(),
                origin, timeProvider.GetUtcNow()),
            cancellationToken);

    public async Task<Result<PlanDto>> ExplainAsync(ExplainRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!sessions.TryGet(new SessionId(request.SessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider)
        {
            return Error.Unsupported("monitor.unsupported", "This connector has no plan view.");
        }

        var text = request.Statement ?? string.Empty;
        if (text.Length > MaxStatementLength)
        {
            return Error.Validation("monitor.plan_too_long", "The statement is too long to explain.");
        }

        var dialect = dialects.Resolve(handle.Context.ConnectorId.Value).Id;
        var split = splitter.Split(dialect, text);
        if (split.Statements.Count != 1 || !split.IsComplete)
        {
            return Error.Validation("monitor.plan_single_statement", "Explain exactly one complete statement.");
        }

        var span = split.Statements[0];
        var script = provider.BuildPlanScript(text.Substring(span.Start, span.Length));
        if (script.IsFailure)
        {
            return script.Error!;
        }

        if (!handle.Lifetime.TryBeginOperation(out var lifetime))
        {
            return ApplicationErrors.SessionNotFound;
        }

        using (lifetime)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, handle.Lifetime.Closing);
            var started = false;
            try
            {
                foreach (var before in script.Value.Before)
                {
                    started = true;
                    var prepared = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, before, null, linked.Token);
                    if (prepared.IsFailure)
                    {
                        return prepared.IsCancelled ? Result<PlanDto>.Cancelled() : prepared.Error!;
                    }
                }

                var rows = await ReadSetAsync(handle, script.Value.Plan, linked.Token);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<PlanDto>.Cancelled() : rows.Error!;
                }

                return rows.Value.Count > MaxPlanLines
                    ? new PlanDto([.. rows.Value.Take(MaxPlanLines)], provider.Origin, Truncated: true)
                    : new PlanDto(rows.Value, provider.Origin);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<PlanDto>.Cancelled();
            }
            finally
            {
                if (started)
                {
                    foreach (var after in script.Value.After)
                    {
                        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                        try
                        {
                            await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, after, null, cleanup.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            // The session is closing; the server drops the plan mode with it.
                        }
                    }
                }
            }
        }
    }

    private async Task<Result<T>> ReadAsync<T>(
        Guid sessionId,
        Func<IMonitoringProvider, DatabaseCommand?> build,
        Func<IReadOnlyList<Dictionary<string, object?>>, string, T> map,
        CancellationToken cancellationToken)
    {
        if (!sessions.TryGet(new SessionId(sessionId), out var handle))
        {
            return ApplicationErrors.SessionNotFound;
        }

        if (handle.Connector.Monitoring is not { } provider || build(provider) is not { } command)
        {
            return Error.Unsupported("monitor.unsupported", "This connector has no such view.");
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
                var rows = await MonitoringUseCases.ReadRowsAsync(handle, command, linked.Token);
                if (rows.IsFailure)
                {
                    return rows.IsCancelled ? Result<T>.Cancelled() : rows.Error!;
                }

                return map(rows.Value, provider.Origin);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                return Result<T>.Cancelled();
            }
        }
    }

    /// <summary>
    /// The last result set as text lines (SQL Server answers with the statement first and the plan after it): the only column as is,
    /// several columns as a header and rows joined by <c> | </c>. Reads one line past the limit so the cut can be told.
    /// </summary>
    private static async Task<Result<IReadOnlyList<string>>> ReadSetAsync(SessionHandle handle, DatabaseCommand command, CancellationToken cancellationToken)
    {
        var run = await handle.Connector.QueryExecutor.ExecuteAsync(handle.Session, command, null, cancellationToken);
        if (run.IsFailure)
        {
            return run.IsCancelled ? Result<IReadOnlyList<string>>.Cancelled() : run.Error!;
        }

        var lines = new List<string>();
        if (run.Value.ResultSets.Count > 0)
        {
            var set = run.Value.ResultSets[^1];
            var single = set.Columns.Count == 1;
            if (!single)
            {
                lines.Add(string.Join(" | ", set.Columns.Select(c => c.Name)));
            }

            await foreach (var row in set.Rows.WithCancellation(cancellationToken))
            {
                lines.AddRange(string.Join(" | ", row.Select(v => v is null or DBNull ? string.Empty : Convert.ToString(v, CultureInfo.InvariantCulture))).Split('\n').Select(l => l.TrimEnd('\r')));
                if (lines.Count > MaxPlanLines)
                {
                    break;
                }
            }
        }

        return lines;
    }

    private static double? Double(Dictionary<string, object?> row, string name)
    {
        var text = MonitoringUseCases.Text(row, name);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;
    }
}
