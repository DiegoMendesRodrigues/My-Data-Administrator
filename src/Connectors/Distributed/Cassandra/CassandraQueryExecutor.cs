using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Cassandra;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;

namespace MyDataAdministrator.Connectors.Cassandra;

/// <summary>
/// Runs one <c>SELECT</c> (ADR-MDA-035). <see cref="CqlGuard"/> refuses anything else before the text reaches the driver. Rows are
/// read page by page; a command may carry the reserved parameter <see cref="SkipParameter"/> (rows to skip, for browsing, since CQL
/// has no offset). Other parameters are bound by name after a prepare, converted to the type of the column.
/// </summary>
internal sealed class CassandraQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Reserved parameter: how many rows to skip before the first one returned.</summary>
    internal const string SkipParameter = "mda_skip";

    /// <summary>Most rows an interactive result keeps.</summary>
    internal const int MaxRows = 10_001;

    private const int PageSize = 1_000;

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

        return new QueryExecutionResult([new QueryResultSet(columns!, EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);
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

    /// <summary>Shows a driver value as the grid and exports expect: scalars as they are, everything else as text or JSON.</summary>
    internal static object? ToDisplay(object? value) => value switch
    {
        null or string or bool or byte[] or Guid or DateTime or DateTimeOffset => value,
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
        System.Numerics.BigInteger big => big.ToString(CultureInfo.InvariantCulture),
        IPAddress address => address.ToString(),
        TimeUuid timeUuid => ((Guid)timeUuid).ToString(),
        LocalDate or LocalTime => value.ToString(),
        System.Collections.IDictionary map => JsonSerializer.Serialize(
            map.Keys.Cast<object>().ToDictionary(k => Convert.ToString(ToDisplay(k), CultureInfo.InvariantCulture) ?? string.Empty, k => ToDisplay(map[k]))),
        System.Collections.IEnumerable list => JsonSerializer.Serialize(list.Cast<object?>().Select(ToDisplay)),
        _ => value.ToString(),
    };

    private static Type ClrTypeOf(CqlColumn column)
    {
        var type = column.Type;
        return type is { IsPrimitive: true } || type == typeof(string) || type == typeof(Guid) || type == typeof(byte[]) || type == typeof(decimal)
            || type == typeof(DateTimeOffset) || type == typeof(DateTime)
            ? type
            : typeof(string);
    }

    private static async Task<Result<Unit>> ReadAsync(
        IDatabaseSession session,
        DatabaseCommand command,
        Func<List<ColumnDefinition>, Task> begin,
        Func<IReadOnlyList<object?>, Task<bool>> onRow,
        CancellationToken cancellationToken)
    {
        if (session is not CassandraSession cassandra)
        {
            return CassandraErrors.SessionMismatch;
        }

        if (!cassandra.IsOpen)
        {
            return CassandraErrors.SessionClosed;
        }

        if (!CqlGuard.IsSingleSelect(command.Text))
        {
            return CassandraErrors.OnlyReads;
        }

        var parameters = new Dictionary<string, object?>(command.Parameters, StringComparer.Ordinal);
        var skip = 0L;
        if (parameters.Remove(SkipParameter, out var skipValue))
        {
            skip = Convert.ToInt64(skipValue, CultureInfo.InvariantCulture);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (command.TimeoutSeconds is > 0)
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds.Value));
        }

        try
        {
            var text = command.Text.Trim().TrimEnd(';');
            Statement statement;
            if (parameters.Count == 0)
            {
                statement = new SimpleStatement(text);
            }
            else
            {
                var prepared = await cassandra.Driver.PrepareAsync(text).WaitAsync(timeout.Token).ConfigureAwait(false);
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var variable in prepared.Variables.Columns)
                {
                    if (parameters.TryGetValue(variable.Name, out var raw))
                    {
                        values[variable.Name] = ForColumn(raw, variable);
                    }
                }

                statement = prepared.Bind(values.Values.ToArray());
            }

            statement.SetPageSize(PageSize);
            var rowSet = await cassandra.Driver.ExecuteAsync(statement).WaitAsync(timeout.Token).ConfigureAwait(false);
            var columns = rowSet.Columns.Select(c => new ColumnDefinition(c.Name, c.TypeCode.ToString().ToLowerInvariant(), ClrTypeOf(c), true)).ToList();
            await begin(columns).ConfigureAwait(false);
            var clr = rowSet.Columns.Select(ClrTypeOf).ToArray();
            var skipped = 0L;
            var more = true;
            while (more)
            {
                foreach (var row in rowSet.GetRows())
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    if (skipped < skip)
                    {
                        skipped++;
                        continue;
                    }

                    var values = new object?[clr.Length];
                    for (var i = 0; i < values.Length; i++)
                    {
                        var value = ToDisplay(row.IsNull(i) ? null : row.GetValue<object>(i));
                        values[i] = value is not null && !clr[i].IsInstanceOfType(value) ? value : Coerce(value, clr[i]);
                    }

                    if (!await onRow(values).ConfigureAwait(false))
                    {
                        return Unit.Value;
                    }
                }

                if (rowSet.IsFullyFetched)
                {
                    more = false;
                }
                else
                {
                    await rowSet.FetchMoreResultsAsync().WaitAsync(timeout.Token).ConfigureAwait(false);
                }
            }

            return Unit.Value;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CassandraErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    private static object? Coerce(object? value, Type target)
    {
        if (value is null || target.IsInstanceOfType(value))
        {
            return value;
        }

        return target == typeof(string)
            ? System.Convert.ToString(value, CultureInfo.InvariantCulture)
            : System.Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }

    /// <summary>Converts a typed filter value to what the column of a prepared statement takes.</summary>
    private static object? ForColumn(object? value, CqlColumn column)
    {
        if (value is null)
        {
            return null;
        }

        return column.TypeCode switch
        {
            ColumnTypeCode.Int => System.Convert.ToInt32(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.SmallInt => System.Convert.ToInt16(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.TinyInt => System.Convert.ToSByte(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.Bigint or ColumnTypeCode.Counter => System.Convert.ToInt64(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.Float => System.Convert.ToSingle(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.Double => System.Convert.ToDouble(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.Decimal => System.Convert.ToDecimal(value, CultureInfo.InvariantCulture),
            ColumnTypeCode.Varint => System.Numerics.BigInteger.Parse(System.Convert.ToString(value, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture),
            ColumnTypeCode.Uuid => value is Guid ? value : Guid.Parse(System.Convert.ToString(value, CultureInfo.InvariantCulture)!),
            ColumnTypeCode.Timeuuid => value is Guid g ? (TimeUuid)g : (TimeUuid)Guid.Parse(System.Convert.ToString(value, CultureInfo.InvariantCulture)!),
            ColumnTypeCode.Timestamp => value is DateTimeOffset ? value : new DateTimeOffset(System.Convert.ToDateTime(value, CultureInfo.InvariantCulture).ToUniversalTime()),
            ColumnTypeCode.Boolean => System.Convert.ToBoolean(value, CultureInfo.InvariantCulture),
            _ => System.Convert.ToString(value, CultureInfo.InvariantCulture),
        };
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
