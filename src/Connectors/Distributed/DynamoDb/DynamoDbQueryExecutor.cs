using System.Diagnostics;
using System.Globalization;
using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.DynamoDb;

/// <summary>
/// Runs one PartiQL <c>SELECT</c> with <c>ExecuteStatement</c> (ADR-MDA-037). <see cref="SingleReadGuard"/> refuses anything else
/// before the text leaves the process. Pages are followed through <c>NextToken</c>. A command may carry the reserved parameter
/// <see cref="SkipParameter"/> (rows to skip, for browsing); the other parameters are the positional <c>?</c> values, in the order of
/// their names (<c>p0</c>, <c>p1</c>…). Columns are the attributes in order of first appearance on the first page.
/// </summary>
internal sealed class DynamoDbQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Reserved parameter: how many rows to skip before the first one returned.</summary>
    internal const string SkipParameter = "mda_skip";

    /// <summary>Reserved parameter: how many rows to return after the skipped ones (the page and one more, for browsing).</summary>
    internal const string TakeParameter = "mda_take";

    /// <summary>Most rows an interactive result keeps.</summary>
    internal const int MaxRows = 10_001;

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        var started = Stopwatch.GetTimestamp();
        var rows = new List<IReadOnlyList<object?>>();
        List<ColumnDefinition>? columns = null;
        var read = await ReadAsync(
            session, command,
            c => { columns = c; return Task.CompletedTask; },
            row =>
            {
                rows.Add(row);
                return Task.FromResult(rows.Count < MaxRows);
            },
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<QueryExecutionResult>.Cancelled() : read.Error!;
        }

        return new QueryExecutionResult([new QueryResultSet(columns ?? [], EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        long count = 0;
        var stopped = false;
        var read = await ReadAsync(
            session, command,
            async c => await sink.BeginAsync(c, cancellationToken).ConfigureAwait(false),
            async row =>
            {
                count++;
                if (await sink.WriteRowAsync([.. row], cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }

                stopped = true;
                return false;
            },
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.IsCancelled ? Result<StreamSummary>.Cancelled() : read.Error!;
        }

        return new StreamSummary(count, stopped);
    }

    /// <summary>Columns (attribute names in order of first appearance, with their types) of a set of items.</summary>
    internal static List<ColumnDefinition> ColumnsOf(IReadOnlyList<Dictionary<string, AttributeValue>> items)
    {
        var order = new List<string>();
        var types = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            foreach (var (name, value) in item)
            {
                if (!types.TryGetValue(name, out var set))
                {
                    types[name] = set = [];
                    order.Add(name);
                }

                set.Add(DynamoDbValues.TypeName(value));
            }
        }

        return [.. order.Select(n =>
        {
            var set = types[n].Where(t => t != "null").ToList();
            var single = set.Count == 1 ? set[0] : null;
            var clr = single switch { "N" => typeof(decimal), "BOOL" => typeof(bool), _ => typeof(string) };
            return new ColumnDefinition(n, single ?? (set.Count == 0 ? "null" : "mixed"), clr, true);
        })];
    }

    private static async Task<Result<Unit>> ReadAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        Func<List<ColumnDefinition>, Task> begin,
        Func<IReadOnlyList<object?>, Task<bool>> onRow,
        CancellationToken cancellationToken)
    {
        if (session is not DynamoDbSession dynamo)
        {
            return DynamoDbErrors.SessionMismatch;
        }

        if (!dynamo.IsOpen)
        {
            return DynamoDbErrors.SessionClosed;
        }

        if (!SingleReadGuard.IsSingleRead(command.Text, "SELECT"))
        {
            return DynamoDbErrors.OnlyReads;
        }

        var skip = 0L;
        var take = long.MaxValue;
        var positional = new List<AttributeValue>();
        foreach (var (name, value) in command.Parameters.OrderBy(p => p.Key.Length).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            if (name == SkipParameter)
            {
                skip = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }
            else if (name == TakeParameter)
            {
                take = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }
            else
            {
                positional.Add(DynamoDbValues.FromParameter(value));
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (command.TimeoutSeconds is > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds.Value));
        }

        try
        {
            var request = new ExecuteStatementRequest
            {
                Statement = command.Text.Trim().TrimEnd(';'),
                Parameters = positional.Count > 0 ? positional : null,
                Limit = take == long.MaxValue ? null : (int)Math.Min(skip + take, 10_000),
            };

            // One pass (every request costs read capacity): the columns are those of the first page that has items.
            List<ColumnDefinition>? columns = null;
            var skipped = 0L;
            var returned = 0L;
            do
            {
                var response = await dynamo.Client.ExecuteStatementAsync(request, timeout.Token).ConfigureAwait(false);
                if (columns is null && (response.Items.Count > 0 || string.IsNullOrEmpty(response.NextToken)))
                {
                    columns = ColumnsOf(response.Items);
                    await begin(columns).ConfigureAwait(false);
                }

                foreach (var item in response.Items)
                {
                    if (skipped < skip)
                    {
                        skipped++;
                        continue;
                    }

                    var values = new object?[columns!.Count];
                    for (var i = 0; i < values.Length; i++)
                    {
                        values[i] = item.TryGetValue(columns[i].Name, out var value) ? Shape(DynamoDbValues.ToDisplay(value), columns[i]) : null;
                    }

                    if (!await onRow(values).ConfigureAwait(false) || ++returned >= take)
                    {
                        return Unit.Value;
                    }
                }

                request.NextToken = response.NextToken;
            }
            while (!string.IsNullOrEmpty(request.NextToken));

            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DynamoDbErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    /// <summary>A text column shows numbers and booleans of mixed attributes as text; the others already fit the column.</summary>
    private static object? Shape(object? value, ColumnDefinition column) => column.ClrType == typeof(string) && value is decimal or bool
        ? Convert.ToString(value, CultureInfo.InvariantCulture)?.ToLowerInvariant()
        : value;

    private static async IAsyncEnumerable<IReadOnlyList<object?>> EnumerateAsync(List<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
