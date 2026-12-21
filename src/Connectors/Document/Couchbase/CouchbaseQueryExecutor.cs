using System.Diagnostics;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Couchbase;

/// <summary>
/// Runs one SQL++ <c>SELECT</c> (ADR-MDA-036). <see cref="SingleReadGuard"/> refuses anything else before the text leaves the process,
/// and the request carries <c>readonly: true</c>, so the query service itself refuses statements that write. Rows come as JSON:
/// objects become columns, anything else (<c>SELECT RAW</c>) becomes one column named <c>value</c>.
/// </summary>
internal sealed class CouchbaseQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Most rows an interactive result keeps.</summary>
    internal const int MaxRows = 10_001;

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        var started = Stopwatch.GetTimestamp();
        var read = await RunAsync(session, command, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<QueryExecutionResult>.Cancelled() : read.Error!;
        }

        using (read.Value)
        {
            var (columns, rows) = Tabulate(read.Value, MaxRows);
            return new QueryExecutionResult([new QueryResultSet(columns, EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);
        }
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(command);
        var read = await RunAsync(session, command, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<StreamSummary>.Cancelled() : read.Error!;
        }

        using (read.Value)
        {
            var (columns, rows) = Tabulate(read.Value, int.MaxValue);
            await sink.BeginAsync(columns, cancellationToken).ConfigureAwait(false);
            long count = 0;
            foreach (var row in rows)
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

    private static (List<ColumnDefinition> Columns, List<IReadOnlyList<object?>> Rows) Tabulate(JsonDocument response, int maxRows)
    {
        var results = response.RootElement.TryGetProperty("results", out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Take(maxRows).ToList()
            : [];
        if (results.Count > 0 && results.All(r => r.ValueKind == JsonValueKind.Object))
        {
            return CouchbaseRows.Tabulate(results);
        }

        // SELECT RAW and the like: one column of values (objects and arrays as JSON text).
        var values = results.Select(r => (IReadOnlyList<object?>)new[] { CouchbaseRows.ToClr(r) }).ToList();
        var type = values.Select(v => v[0]?.GetType()).Distinct().ToList();
        var clr = type is [{ } single] ? single : typeof(string);
        if (clr == typeof(string))
        {
            values = [.. values.Select(v => (IReadOnlyList<object?>)new[] { v[0] is null ? null : System.Convert.ToString(v[0], System.Globalization.CultureInfo.InvariantCulture) })];
        }

        return ([new ColumnDefinition("value", results.Count == 0 ? "null" : CouchbaseRows.TypeName(results[0]), clr, true)], values);
    }

    private static async Task<Result<JsonDocument>> RunAsync(IDatabaseSession session, DatabaseCommand command, CancellationToken cancellationToken)
    {
        if (session is not CouchbaseSession couchbase)
        {
            return CouchbaseErrors.SessionMismatch;
        }

        if (!couchbase.IsOpen)
        {
            return CouchbaseErrors.SessionClosed;
        }

        if (!SingleReadGuard.IsSingleRead(command.Text, "SELECT", "WITH"))
        {
            return CouchbaseErrors.OnlyReads;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (command.TimeoutSeconds is > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds.Value + 5));
        }

        var text = command.Text.Trim().TrimEnd(';');
        return await CouchbaseHttp.QueryAsync(couchbase.Query, text, command.Parameters, command.TimeoutSeconds, timeout.Token).ConfigureAwait(false);
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> EnumerateAsync(List<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
