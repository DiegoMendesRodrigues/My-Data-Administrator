using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using StackExchange.Redis;

namespace MyDataAdministrator.Connectors.Redis;

/// <summary>
/// Writes one key at a time (ADR-MDA-081): each change is a conditional transaction (WATCH, MULTI, EXEC) that confirms what was
/// read, keeps the expiry, and is never sent twice. A list item is removed by position: a random marker takes its place and only
/// the marker is removed. Nothing else in this connector writes (an architecture test checks it).
/// </summary>
internal sealed class RedisKeyEditor : IKeyValueEditProvider
{
    /// <summary>Largest value shown for editing.</summary>
    internal const int MaxValueBytes = 1024 * 1024;

    /// <summary>Most fields, items or members read of one key.</summary>
    internal const int MaxItems = 10_000;

    private const int ProgressStep = 500;

    private const int MaxStreamEntries = 1_000;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task<Result<KeySnapshot>> ReadAsync(
        IDatabaseSession session, int database, byte[] key, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(key);
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        if (!redis.IsOpen)
        {
            return RedisErrors.SessionClosed;
        }

        try
        {
            var db = redis.Multiplexer.GetDatabase(database);
            var snapshot = ReadSnapshotAsync(db, redis.Multiplexer, database, key, progress, cancellationToken);
            return await snapshot.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return RedisErrors.From(ex, cancellationToken.IsCancellationRequested);
        }
    }

    public async Task<Result<Unit>> ApplyAsync(IDatabaseSession session, KeyChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(change);
        if (session is not RedisSession redis)
        {
            return RedisErrors.SessionMismatch;
        }

        if (!redis.IsOpen)
        {
            return RedisErrors.SessionClosed;
        }

        if (redis.ReadOnly)
        {
            return RedisErrors.ReadOnly;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Error.Cancelled;
        }

        var db = redis.Multiplexer.GetDatabase(change.Database);
        var keepTtl = true;
        var key = (RedisKey)change.Key;
        try
        {
            if (change.Kind == KeyChangeKind.SetText)
            {
                // KEEPTTL exists since Redis 6; before it, a text with expiry is left alone.
                keepTtl = ServerVersion(redis.Multiplexer) >= new Version(6, 0);
                if (!keepTtl && await db.KeyTimeToLiveAsync(key).WaitAsync(cancellationToken).ConfigureAwait(false) is not null)
                {
                    return RedisErrors.KeepTtlUnavailable;
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return RedisErrors.From(ex, cancellationToken.IsCancellationRequested);
        }

        var transaction = db.CreateTransaction();
        var queued = new List<Task>();
        Task<long>? removed = null;
        Task<bool>? done = null;
        byte[]? marker = null;
        switch (change.Kind)
        {
            case KeyChangeKind.SetText:
                transaction.AddCondition(Condition.StringEqual(key, change.OldValue));
                queued.Add(keepTtl
                    ? transaction.StringSetAsync(key, change.NewValue, expiry: null, keepTtl: true)
                    : transaction.StringSetAsync(key, change.NewValue));
                break;
            case KeyChangeKind.HashAdd:
                // HLEN > 0 also proves the key is still a hash, so an expired one is not recreated without expiry.
                transaction.AddCondition(Condition.HashLengthGreaterThan(key, 0));
                transaction.AddCondition(Condition.HashNotExists(key, change.Field));
                queued.Add(transaction.HashSetAsync(key, change.Field, change.NewValue));
                break;
            case KeyChangeKind.HashSet:
                transaction.AddCondition(Condition.HashEqual(key, change.Field, change.OldValue));
                queued.Add(transaction.HashSetAsync(key, change.Field, change.NewValue));
                break;
            case KeyChangeKind.HashRemove:
                transaction.AddCondition(Condition.HashEqual(key, change.Field, change.OldValue));
                queued.Add(transaction.HashDeleteAsync(key, change.Field));
                break;
            case KeyChangeKind.ListPushHead:
            case KeyChangeKind.ListPushTail:
                transaction.AddCondition(Condition.ListLengthGreaterThan(key, 0));
                queued.Add(change.Kind == KeyChangeKind.ListPushHead
                    ? transaction.ListLeftPushAsync(key, change.NewValue)
                    : transaction.ListRightPushAsync(key, change.NewValue));
                break;
            case KeyChangeKind.ListSet:
                AddListConditions(transaction, change);
                queued.Add(transaction.ListSetByIndexAsync(key, change.Index!.Value, change.NewValue));
                break;
            case KeyChangeKind.ListRemove:
                AddListConditions(transaction, change);
                marker = NewMarker();
                queued.Add(transaction.ListSetByIndexAsync(key, change.Index!.Value, marker));
                removed = transaction.ListRemoveAsync(key, marker, 1);
                queued.Add(removed);
                break;
            case KeyChangeKind.SetAdd:
                transaction.AddCondition(Condition.SetLengthGreaterThan(key, 0));
                transaction.AddCondition(Condition.SetNotContains(key, change.NewValue));
                queued.Add(transaction.SetAddAsync(key, change.NewValue));
                break;
            case KeyChangeKind.SetRemove:
                transaction.AddCondition(Condition.SetContains(key, change.OldValue));
                queued.Add(transaction.SetRemoveAsync(key, change.OldValue));
                break;
            case KeyChangeKind.SortedSetAdd:
                transaction.AddCondition(Condition.SortedSetLengthGreaterThan(key, 0));
                transaction.AddCondition(Condition.SortedSetNotContains(key, change.NewValue));
                queued.Add(transaction.SortedSetAddAsync(key, change.NewValue, change.NewScore!.Value));
                break;
            case KeyChangeKind.SortedSetScore:
                transaction.AddCondition(Condition.SortedSetEqual(key, change.OldValue, change.OldScore!.Value));
                queued.Add(transaction.SortedSetAddAsync(key, change.OldValue, change.NewScore!.Value));
                break;
            case KeyChangeKind.SortedSetRemove:
                transaction.AddCondition(Condition.SortedSetEqual(key, change.OldValue, change.OldScore!.Value));
                queued.Add(transaction.SortedSetRemoveAsync(key, change.OldValue));
                break;
            case KeyChangeKind.Create:
                transaction.AddCondition(Condition.KeyNotExists(key));
                queued.Add(Create(transaction, change));
                if (change.TtlSeconds is { } initial)
                {
                    queued.Add(transaction.KeyExpireAsync(key, TimeSpan.FromSeconds(initial)));
                }

                break;
            case KeyChangeKind.DeleteKey:
                AddTypeCondition(transaction, change);
                queued.Add(transaction.KeyDeleteAsync(key));
                break;
            case KeyChangeKind.SetExpiry:
                AddTypeCondition(transaction, change);
                queued.Add(transaction.KeyExpireAsync(key, TimeSpan.FromSeconds(change.TtlSeconds!.Value)));
                break;
            case KeyChangeKind.RemoveExpiry:
                AddTypeCondition(transaction, change);
                queued.Add(transaction.KeyPersistAsync(key));
                break;
            case KeyChangeKind.StreamAdd:
                if (StreamFields(change.NewValue!) is not { } fields)
                {
                    return RedisErrors.StreamFieldsInvalid;
                }

                AddTypeCondition(transaction, change);
                queued.Add(transaction.StreamAddAsync(key, fields));
                break;
            case KeyChangeKind.StreamRemove:
                AddTypeCondition(transaction, change);
                removed = transaction.StreamDeleteAsync(key, [(RedisValue)change.Field]);
                queued.Add(removed);
                break;
            case KeyChangeKind.StreamTrim:
                AddTypeCondition(transaction, change);
                queued.Add(transaction.StreamTrimAsync(key, change.Keep!.Value));
                break;
            case KeyChangeKind.GroupCreate:
                AddTypeCondition(transaction, change);
                var start = change.NewValue is { Length: > 0 } from ? (RedisValue)from : (RedisValue)"$";
                done = transaction.StreamCreateConsumerGroupAsync(key, change.Field, start, createStream: false);
                queued.Add(done);
                break;
            case KeyChangeKind.GroupRemove:
                AddTypeCondition(transaction, change);
                done = transaction.StreamDeleteConsumerGroupAsync(key, change.Field);
                queued.Add(done);
                break;
            case KeyChangeKind.Rename:
                // RENAMENX with both conditions: another key is never overwritten.
                AddTypeCondition(transaction, change);
                transaction.AddCondition(Condition.KeyNotExists(change.NewValue));
                done = transaction.KeyRenameAsync(key, change.NewValue, When.NotExists);
                queued.Add(done);
                break;
            default:
                return RedisErrors.Unsupported("this change");
        }

        try
        {
            if (!await transaction.ExecuteAsync().WaitAsync(cancellationToken).ConfigureAwait(false))
            {
                return ItemEditErrors.Conflict;
            }
        }
        catch (Exception ex) when (ex is RedisServerException or RedisCommandException)
        {
            // Refused before EXEC ran (permission, memory, read-only replica): nothing was written.
            return ItemEditErrors.Rejected(ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }

        try
        {
            await Task.WhenAll(queued).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (removed is not null && await removed.ConfigureAwait(false) != 1)
            {
                return marker is null ? ItemEditErrors.Conflict : MarkerLeft(marker, change.Index!.Value);
            }

            if (done is not null && !await done.ConfigureAwait(false))
            {
                return ItemEditErrors.Conflict;
            }

            return Unit.Value;
        }
        catch (RedisServerException ex)
        {
            return marker is null ? ItemEditErrors.Rejected(ex.Message) : MarkerLeft(marker, change.Index!.Value);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ItemEditErrors.ResultUnknown;
        }
    }

    private static Error MarkerLeft(byte[] marker, long index) => new(
        ItemEditErrors.MarkerLeftCode,
        $"The item was replaced by a marker that was not removed: {Encoding.ASCII.GetString(marker)} at position {index}. Read the list again.",
        ErrorCategory.Provider);

    private static byte[] NewMarker() => Encoding.ASCII.GetBytes("mda-removed-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

    private static Task Create(ITransaction transaction, KeyChange change) => change.Type switch
    {
        KeyKind.String => transaction.StringSetAsync(change.Key, change.NewValue),
        KeyKind.Hash => transaction.HashSetAsync(change.Key, change.Field, change.NewValue),
        KeyKind.List => transaction.ListRightPushAsync(change.Key, change.NewValue),
        KeyKind.Set => transaction.SetAddAsync(change.Key, change.NewValue),
        KeyKind.Stream or KeyKind.Other => throw new InvalidOperationException("This type of key is not created here."),
        _ => transaction.SortedSetAddAsync(change.Key, change.NewValue, change.NewScore!.Value),
    };

    // The item, its position, the length and the neighbours must be what the user saw (ADR-MDA-081).
    private static void AddListConditions(ITransaction transaction, KeyChange change)
    {
        var key = (RedisKey)change.Key;
        var index = change.Index!.Value;
        var length = change.Length!.Value;
        transaction.AddCondition(Condition.ListLengthEqual(key, length));
        transaction.AddCondition(Condition.ListIndexEqual(key, index, change.OldValue));
        if (index > 0)
        {
            transaction.AddCondition(Condition.ListIndexEqual(key, index - 1, change.Previous));
        }

        if (index < length - 1)
        {
            transaction.AddCondition(Condition.ListIndexEqual(key, index + 1, change.Next));
        }
        else
        {
            transaction.AddCondition(Condition.ListIndexNotExists(key, length));
        }
    }

    // The type of the key must be the one read: a length command fails on another type.
    private static void AddTypeCondition(ITransaction transaction, KeyChange change)
    {
        var key = (RedisKey)change.Key;
        transaction.AddCondition(Condition.KeyExists(key));
        Condition? condition = change.Type switch
        {
            KeyKind.String => Condition.StringLengthGreaterThan(key, -1),
            KeyKind.Hash => Condition.HashLengthGreaterThan(key, 0),
            KeyKind.List => Condition.ListLengthGreaterThan(key, 0),
            KeyKind.Set => Condition.SetLengthGreaterThan(key, 0),
            KeyKind.SortedSet => Condition.SortedSetLengthGreaterThan(key, 0),
            KeyKind.Stream => Condition.StreamLengthGreaterThan(key, -1),
            _ => null,
        };
        if (condition is not null)
        {
            transaction.AddCondition(condition);
        }
    }

    private static Version ServerVersion(IConnectionMultiplexer multiplexer) =>
        multiplexer.GetServer(multiplexer.GetEndPoints()[0]).Version;

    private static async Task<Result<KeySnapshot>> ReadSnapshotAsync(
        IDatabase db, IConnectionMultiplexer multiplexer, int number, byte[] name,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var key = (RedisKey)name;
        var type = await db.KeyTypeAsync(key).ConfigureAwait(false);
        if (type == RedisType.None)
        {
            return RedisErrors.KeyNotFound;
        }

        var ttl = await db.KeyTimeToLiveAsync(key).ConfigureAwait(false);
        var items = new List<KeyItem>();
        var groups = new List<byte[]>();
        byte[]? text = null;
        long length = 0;

        void Report()
        {
            if (items.Count % ProgressStep == 0)
            {
                progress?.Report(new OperationProgress("read", items.Count, Math.Min(length, MaxItems), null));
            }
        }

        KeyKind kind;
        switch (type)
        {
            case RedisType.String:
                kind = KeyKind.String;
                length = await db.StringLengthAsync(key).ConfigureAwait(false);
                if (length <= MaxValueBytes)
                {
                    text = (byte[]?)await db.StringGetAsync(key).ConfigureAwait(false) ?? [];
                }

                break;
            case RedisType.Hash:
                kind = KeyKind.Hash;
                length = await db.HashLengthAsync(key).ConfigureAwait(false);
                var entries = new List<HashEntry>();
                await foreach (var entry in db.HashScanAsync(key, pageSize: 250).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    entries.Add(entry);
                    items.Add(new KeyItem(items.Count, (byte[]?)entry.Name ?? [], (byte[]?)entry.Value ?? [], null, false));
                    Report();
                    if (items.Count >= MaxItems)
                    {
                        break;
                    }
                }

                await MarkExpiringFieldsAsync(db, multiplexer, key, entries, items).ConfigureAwait(false);
                break;
            case RedisType.List:
                kind = KeyKind.List;
                length = await db.ListLengthAsync(key).ConfigureAwait(false);
                var values = await db.ListRangeAsync(key, 0, MaxItems - 1).ConfigureAwait(false);
                items.AddRange(values.Select((v, i) => new KeyItem(i, null, (byte[]?)v ?? [], null, false)));
                if (length > values.Length)
                {
                    // The last item too, the only one besides the first that a very long list allows to change, with the one
                    // before it, which confirms its position. An item whose neighbour was not read stays read-only.
                    var from = Math.Max(values.Length, length - 2);
                    var tail = await db.ListRangeAsync(key, from, length - 1).ConfigureAwait(false);
                    if (from > values.Length)
                    {
                        items[^1] = items[^1] with { ReadOnly = true };
                    }

                    items.AddRange(tail.Select((v, i) => new KeyItem(from + i, null, (byte[]?)v ?? [], null, from > values.Length && from + i < length - 1)));
                }

                break;
            case RedisType.Set:
                kind = KeyKind.Set;
                length = await db.SetLengthAsync(key).ConfigureAwait(false);
                await foreach (var member in db.SetScanAsync(key, pageSize: 250).WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    items.Add(new KeyItem(items.Count, null, (byte[]?)member ?? [], null, false));
                    Report();
                    if (items.Count >= MaxItems)
                    {
                        break;
                    }
                }

                break;
            case RedisType.SortedSet:
                kind = KeyKind.SortedSet;
                length = await db.SortedSetLengthAsync(key).ConfigureAwait(false);
                var scored = await db.SortedSetRangeByRankWithScoresAsync(key, 0, MaxItems - 1).ConfigureAwait(false);
                items.AddRange(scored.Select((e, i) => new KeyItem(i, null, (byte[]?)e.Element ?? [], e.Score, false)));
                break;
            case RedisType.Stream:
                kind = KeyKind.Stream;
                length = await db.StreamLengthAsync(key).ConfigureAwait(false);
                foreach (var entry in await db.StreamRangeAsync(key, count: MaxStreamEntries).ConfigureAwait(false))
                {
                    items.Add(new KeyItem(items.Count, (byte[]?)entry.Id ?? [], Fields(entry), null, false));
                }

                groups.AddRange((await db.StreamGroupInfoAsync(key).ConfigureAwait(false)).Select(g => Encoding.UTF8.GetBytes(g.Name)));
                break;
            default:
                kind = KeyKind.Other;
                break;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Name?.Length > MaxValueBytes || item.Value?.Length > MaxValueBytes)
            {
                items[i] = item with { ReadOnly = true };
            }
        }

        return new KeySnapshot(number, name, kind, ttl, length, text, items) { Groups = groups };
    }

    private static byte[] Fields(StreamEntry entry) => JsonSerializer.SerializeToUtf8Bytes(
        entry.Values.GroupBy(v => v.Name.ToString(), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Value.ToString()));

    /// <summary>The fields of a new stream entry: one JSON object of text values; <c>null</c> when it is anything else.</summary>
    internal static NameValueEntry[]? StreamFields(byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var fields = document.RootElement.EnumerateObject().ToArray();
            return fields.Length > 0 && fields.All(f => f.Value.ValueKind == JsonValueKind.String)
                ? [.. fields.Select(f => new NameValueEntry(f.Name, f.Value.GetString()))]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A field with its own expiry (Redis 7.4) would lose it when written again.
    private static async Task MarkExpiringFieldsAsync(
        IDatabase db, IConnectionMultiplexer multiplexer, RedisKey key, List<HashEntry> entries, List<KeyItem> items)
    {
        if (entries.Count == 0)
        {
            return;
        }

        // Asked of every server: Valkey reports an older version and may still have field expiry.
        long[] left;
        try
        {
            left = await db.HashFieldGetTimeToLiveAsync(key, [.. entries.Select(e => e.Name)]).ConfigureAwait(false);
        }
        catch (RedisServerException) when (ServerVersion(multiplexer) < new Version(7, 4))
        {
            return;
        }
        for (var i = 0; i < left.Length && i < items.Count; i++)
        {
            if (left[i] >= 0)
            {
                items[i] = items[i] with { ReadOnly = true };
            }
        }
    }

    /// <summary>Text that can be edited: UTF-8 and at most 1 MiB; anything else is shown and never written.</summary>
    internal static bool Editable(byte[]? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value.Length > MaxValueBytes)
        {
            return false;
        }

        try
        {
            StrictUtf8.GetString(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
