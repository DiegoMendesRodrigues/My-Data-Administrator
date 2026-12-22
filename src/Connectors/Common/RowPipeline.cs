using System.Diagnostics;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Common;

/// <summary>Reads rows and hands them over: the columns once, then row by row until the receiver answers false.</summary>
/// <param name="begin">Receives the columns, before any row.</param>
/// <param name="onRow">Receives a row; false stops the read.</param>
public delegate Task<Result<Unit>> RowReader(Func<List<ColumnDefinition>, Task> begin, Func<IReadOnlyList<object?>, Task<bool>> onRow);

/// <summary>The two ways a connector gives its rows: kept in a result, or streamed to a sink.</summary>
public static class RowPipeline
{
    /// <summary>Reads at most <paramref name="maxRows"/> rows into a result.</summary>
    public static async Task<Result<QueryExecutionResult>> CollectAsync(RowReader read, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(read);
        var started = Stopwatch.GetTimestamp();
        var rows = new List<IReadOnlyList<object?>>();
        List<ColumnDefinition> columns = [];
        var outcome = await read(
            c => { columns = c; return Task.CompletedTask; },
            row =>
            {
                rows.Add(row);
                return Task.FromResult(rows.Count < maxRows);
            }).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.IsCancelled ? Result<QueryExecutionResult>.Cancelled() : outcome.Error!;
        }

        return new QueryExecutionResult([QueryResultSet.FromRows(columns, rows)], null, Stopwatch.GetElapsedTime(started), null);
    }

    /// <summary>Reads every row into <paramref name="sink"/>, one at a time.</summary>
    public static async Task<Result<StreamSummary>> StreamAsync(RowReader read, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(sink);
        long count = 0;
        var stopped = false;
        var outcome = await read(
            async c => await sink.BeginAsync(c, cancellationToken).ConfigureAwait(false),
            async row =>
            {
                count++;
                stopped = !await sink.WriteRowAsync([.. row], cancellationToken).ConfigureAwait(false);
                return !stopped;
            }).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.IsCancelled ? Result<StreamSummary>.Cancelled() : outcome.Error!;
        }

        return new StreamSummary(count, stopped);
    }

    /// <summary>Runs the command through <paramref name="executor"/>, which keeps the whole result, and then hands the rows to <paramref name="sink"/>.</summary>
    public static async Task<Result<StreamSummary>> StreamBufferedAsync(
        IQueryExecutor executor, IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(executor);
        ArgumentNullException.ThrowIfNull(sink);
        var executed = await executor.ExecuteAsync(session, command, null, cancellationToken).ConfigureAwait(false);
        if (executed.IsFailure)
        {
            return executed.IsCancelled ? Result<StreamSummary>.Cancelled() : executed.Error!;
        }

        var set = executed.Value.ResultSets[0];
        await sink.BeginAsync(set.Columns, cancellationToken).ConfigureAwait(false);
        long count = 0;
        await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            count++;
            if (!await sink.WriteRowAsync([.. row], cancellationToken).ConfigureAwait(false))
            {
                return new StreamSummary(count, true);
            }
        }

        return new StreamSummary(count, false);
    }
}
