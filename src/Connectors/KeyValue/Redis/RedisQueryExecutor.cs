using System.Diagnostics;
using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Runs the read-only key-value commands (ADR-MDA-024): <c>scan</c>, <c>read</c> and <c>info</c>. The text is validated by
/// <see cref="KeyValueCommand.Parse"/>, so nothing here can write, delete or expire a key. Keys are listed with SCAN (never KEYS)
/// and sorted, over at most <see cref="MaxScannedKeys"/> matches, so pages are stable.
/// </summary>
internal sealed class RedisQueryExecutor : IQueryExecutor, IStreamingQueryExecutor
{
    /// <summary>Most matching keys one scan collects.</summary>
    internal const int MaxScannedKeys = 100_000;

    private const int MaxStringBytes = 1024 * 1024;
    private const int TypeBatch = 500;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<Result<QueryExecutionResult>> ExecuteAsync(
        IDatabaseSession session, DatabaseCommand command, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(command);
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        if (!redis.IsOpen)
        {
            return RedisErrors.SessionClosed;
        }

        var parsed = KeyValueCommand.Parse(command.Text);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var request = parsed.Value;
        var number = request.Database ?? redis.Database ?? 0;
        var started = Stopwatch.GetTimestamp();
        try
        {
            var multiplexer = redis.Multiplexer;
            var database = multiplexer.GetDatabase(number);
            var server = multiplexer.GetServer(multiplexer.GetEndPoints()[0]);
            var work = request.Kind switch
            {
                KeyValueCommandKind.Scan => ScanAsync(server, database, number, request, cancellationToken),
                KeyValueCommandKind.Read => ReadAsync(database, request, cancellationToken),
                _ => InfoAsync(server, request),
            };
            var (columns, rows) = await work.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new QueryExecutionResult([new QueryResultSet(columns, EnumerateAsync(rows))], null, Stopwatch.GetElapsedTime(started), null);
        }
        catch (KeyNotFoundException)
        {
            return RedisErrors.KeyNotFound;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return RedisErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public async Task<Result<StreamSummary>> StreamAsync(
        IDatabaseSession session, DatabaseCommand command, IRowSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var executed = await ExecuteAsync(session, command, null, cancellationToken).ConfigureAwait(false);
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

    /// <summary>Shows bytes as text when they are valid UTF-8, otherwise as <c>0x</c> and hexadecimal.</summary>
    internal static string? Text(RedisValue value)
    {
        if (value.IsNull)
        {
            return null;
        }

        var bytes = (byte[]?)value ?? [];
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (ArgumentException)
        {
            return "0x" + Convert.ToHexString(bytes);
        }
    }

    internal static async Task<(List<ColumnDefinition>, List<IReadOnlyList<object?>>)> ScanAsync(
        IServer server, IDatabase database, int number, KeyValueCommand request, CancellationToken cancellationToken)
    {
        var keys = new List<string>();
        await foreach (var key in server.KeysAsync(number, request.Argument, 1000).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            keys.Add(key.ToString());
            if (keys.Count >= MaxScannedKeys)
            {
                break;
            }
        }

        keys.Sort(StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<object?>>();

        // Without a type filter the page is known from the sorted keys, so only its keys are asked for their type.
        var filtered = request.Type is not null;
        var skipped = filtered ? 0 : request.Skip;
        for (var offset = skipped; offset < keys.Count && rows.Count < request.Limit; offset += TypeBatch)
        {
            var size = Math.Min(filtered ? TypeBatch : Math.Min(TypeBatch, request.Limit - rows.Count), keys.Count - offset);
            var chunk = keys.GetRange(offset, size);
            var types = await Task.WhenAll(chunk.Select(k => database.KeyTypeAsync(k))).ConfigureAwait(false);
            for (var i = 0; i < chunk.Count && rows.Count < request.Limit; i++)
            {
                var type = types[i].ToString().ToLowerInvariant();
                if (filtered && type != request.Type)
                {
                    continue;
                }

                if (skipped < request.Skip)
                {
                    skipped++;
                    continue;
                }

                rows.Add(new object?[] { chunk[i], type, null });
            }
        }

        var ttls = await Task.WhenAll(rows.Select(r => database.KeyTimeToLiveAsync((string)r[0]!))).ConfigureAwait(false);
        for (var i = 0; i < rows.Count; i++)
        {
            ((object?[])rows[i])[2] = ttls[i] is { } ttl ? (long)Math.Ceiling(ttl.TotalSeconds) : null;
        }

        return (
            [new("key", "string", typeof(string), false), new("type", "string", typeof(string), false), new("ttl_seconds", "int64", typeof(long), true)],
            rows);
    }

    private static async Task<(List<ColumnDefinition>, List<IReadOnlyList<object?>>)> ReadAsync(
        IDatabase database, KeyValueCommand request, CancellationToken cancellationToken)
    {
        var key = (RedisKey)request.Argument;
        var type = await database.KeyTypeAsync(key).ConfigureAwait(false);
        var limit = request.Limit;
        var rows = new List<IReadOnlyList<object?>>();
        List<ColumnDefinition> Columns(params (string Name, Type Clr)[] names) =>
            [.. names.Select(n => new ColumnDefinition(n.Name, n.Clr == typeof(double) ? "double" : n.Clr == typeof(long) ? "int64" : "string", n.Clr, true))];

        switch (type)
        {
            case RedisType.String:
                var length = await database.StringLengthAsync(key).ConfigureAwait(false);
                var value = length > MaxStringBytes
                    ? await database.StringGetRangeAsync(key, 0, MaxStringBytes - 1).ConfigureAwait(false)
                    : await database.StringGetAsync(key).ConfigureAwait(false);
                rows.Add(new object?[] { Text(value), length });
                return (Columns(("value", typeof(string)), ("length", typeof(long))), rows);
            case RedisType.Hash:
                await foreach (var entry in database.HashScanAsync(key, pageSize: 250).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add(new object?[] { Text(entry.Name), Text(entry.Value) });
                    if (rows.Count >= limit)
                    {
                        break;
                    }
                }

                rows.Sort((a, b) => string.CompareOrdinal((string?)a[0], (string?)b[0]));
                return (Columns(("field", typeof(string)), ("value", typeof(string))), rows);
            case RedisType.List:
                var items = await database.ListRangeAsync(key, 0, limit - 1).ConfigureAwait(false);
                rows.AddRange(items.Select((v, i) => (IReadOnlyList<object?>)new object?[] { (long)i, Text(v) }));
                return (Columns(("index", typeof(long)), ("value", typeof(string))), rows);
            case RedisType.Set:
                await foreach (var member in database.SetScanAsync(key, pageSize: 250).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add(new object?[] { Text(member) });
                    if (rows.Count >= limit)
                    {
                        break;
                    }
                }

                rows.Sort((a, b) => string.CompareOrdinal((string?)a[0], (string?)b[0]));
                return (Columns(("member", typeof(string))), rows);
            case RedisType.SortedSet:
                var scored = await database.SortedSetRangeByRankWithScoresAsync(key, 0, limit - 1).ConfigureAwait(false);
                rows.AddRange(scored.Select(e => (IReadOnlyList<object?>)new object?[] { Text(e.Element), e.Score }));
                return (Columns(("member", typeof(string)), ("score", typeof(double))), rows);
            case RedisType.Stream:
                var entries = await database.StreamRangeAsync(key, count: limit).ConfigureAwait(false);
                rows.AddRange(entries.Select(e => (IReadOnlyList<object?>)new object?[]
                {
                    e.Id.ToString(),
                    string.Join(", ", e.Values.Select(v => $"{Text(v.Name)}={Text(v.Value)}")),
                }));
                return (Columns(("id", typeof(string)), ("fields", typeof(string))), rows);
            case RedisType.None:
                throw new KeyNotFoundException();
            default:
                rows.Add(new object?[] { type.ToString().ToLowerInvariant(), "Values of this type are not shown." });
                return (Columns(("type", typeof(string)), ("note", typeof(string))), rows);
        }
    }

    private static async Task<(List<ColumnDefinition>, List<IReadOnlyList<object?>>)> InfoAsync(IServer server, KeyValueCommand request)
    {
        var rows = (await ReadInfoAsync(server, request.Argument.ToLowerInvariant()).ConfigureAwait(false))
            .Select(p => (IReadOnlyList<object?>)new object?[] { p.Key, p.Value }).ToList();
        return ([new("property", "string", typeof(string), false), new("value", "string", typeof(string), true)], rows);
    }

    /// <summary>Runs <c>INFO section</c> and returns its <c>name:value</c> lines (the section name was validated against a fixed list).</summary>
    internal static async Task<List<KeyValuePair<string, string>>> ReadInfoAsync(IServer server, string section)
    {
        var text = await server.InfoRawAsync(section).ConfigureAwait(false) ?? string.Empty;
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (line[0] != '#' && colon > 0)
            {
                pairs.Add(new(line[..colon], line[(colon + 1)..]));
            }
        }

        return pairs;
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
