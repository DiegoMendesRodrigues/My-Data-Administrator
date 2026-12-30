using System.Text;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.TestSupport;
using StackExchange.Redis;

namespace MyDataAdministrator.IntegrationTests.Redis;

/// <summary>
/// Writing one key against a disposable server (ADR-MDA-081); skipped without <c>MDA_TEST_REDIS</c>. Uses database 10, with
/// keys of its own.
/// </summary>
public class RedisKeyEditTests : IAsyncLifetime
{
    private const int Number = 10;

    private readonly string _prefix = "mda_" + Guid.NewGuid().ToString("N") + ":";
    private readonly List<RedisKey> _keys = [];
    private string _endpoint = string.Empty;
    private ConnectionMultiplexer? _mux;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RedisConnector? _created;

    private protected virtual RedisConnector Create() => new(TimeProvider.System);

    private protected virtual string Variable => "MDA_TEST_REDIS";

    private RedisConnector _connector => _created ??= Create();

    private IKeyValueEditProvider Editor => _connector.KeyValueEditor!;

    private IDatabase Db => _mux!.GetDatabase(Number);

    public async ValueTask InitializeAsync()
    {
        _endpoint = TestServers.ConnectionString(Variable, "Redis key editor");
        _mux = await ConnectionMultiplexer.ConnectAsync(_endpoint);
        _session = await OpenAsync(readOnly: false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        if (_mux is not null)
        {
            await Db.KeyDeleteAsync([.. _keys]);
            await _mux.DisposeAsync();
        }
    }

    private async Task<IDatabaseSession> OpenAsync(bool readOnly)
    {
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(_endpoint, "10", null, null, readOnly, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        return opened.Value;
    }

    private string Name(string name)
    {
        _keys.Add(_prefix + name);
        return _prefix + name;
    }

    private static byte[] B(string text) => Encoding.UTF8.GetBytes(text);

    private async Task<KeySnapshot> ReadAsync(string key)
    {
        var read = await Editor.ReadAsync(_session!, Number, B(key), null, Ct);
        Assert.True(read.IsSuccess, read.Error?.Message);
        return read.Value;
    }

    private Task<Result<Unit>> ApplyAsync(string key, KeyKind type, KeyChangeKind kind, Func<KeyChange, KeyChange>? with = null)
    {
        var change = new KeyChange(Number, B(key), type, kind);
        return Editor.ApplyAsync(_session!, with?.Invoke(change) ?? change, Ct);
    }

    private async Task<string[]> ListAsync(string key) => [.. (await Db.ListRangeAsync(key)).Select(v => (string)v!)];

    private static KeyChange At(KeyChange change, string[] items, int index) => change with
    {
        Index = index,
        Length = items.Length,
        OldValue = B(items[index]),
        Previous = index > 0 ? B(items[index - 1]) : null,
        Next = index < items.Length - 1 ? B(items[index + 1]) : null,
    };

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ListRemove_RemovesThatPosition_EvenWithRepeatedItems(int index)
    {
        var key = Name("list" + index);
        string[] items = ["x", "x", "x", "x", "y"];
        await Db.ListRightPushAsync(key, [.. items.Select(i => (RedisValue)i)]);
        await Db.KeyExpireAsync(key, TimeSpan.FromHours(1));

        var result = await ApplyAsync(key, KeyKind.List, KeyChangeKind.ListRemove, c => At(c, items, index));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(items.Where((_, i) => i != index), await ListAsync(key));
        Assert.NotNull(await Db.KeyTimeToLiveAsync(key));
    }

    [Fact]
    public async Task ListChange_OnAListThatChanged_IsAConflict()
    {
        var key = Name("conflict");
        string[] items = ["a", "b", "c"];
        await Db.ListRightPushAsync(key, ["a", "b", "c"]);
        await Db.ListSetByIndexAsync(key, 2, "z");

        var result = await ApplyAsync(key, KeyKind.List, KeyChangeKind.ListSet, c => At(c, items, 1) with { NewValue = B("B") });

        Assert.Equal(ItemEditErrors.ConflictCode, result.Error!.Code);
        Assert.Equal(["a", "b", "z"], await ListAsync(key));
    }

    [Fact]
    public async Task SetText_KeepsTheExpiry_AndRefusesAChangedValue()
    {
        var key = Name("text");
        await Db.StringSetAsync(key, "old", TimeSpan.FromHours(1));
        var snapshot = await ReadAsync(key);
        Assert.Equal("old", Encoding.UTF8.GetString(snapshot.Text!));

        var first = await ApplyAsync(key, KeyKind.String, KeyChangeKind.SetText, c => c with { OldValue = B("old"), NewValue = B("new") });
        var stale = await ApplyAsync(key, KeyKind.String, KeyChangeKind.SetText, c => c with { OldValue = B("old"), NewValue = B("other") });

        Assert.True(first.IsSuccess, first.Error?.Message);
        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);
        Assert.Equal("new", (string?)await Db.StringGetAsync(key));
        Assert.NotNull(await Db.KeyTimeToLiveAsync(key));
    }

    [Fact]
    public async Task HashSetAndSortedSet_ChangeOneItem_KeepingTheExpiry()
    {
        var hash = Name("hash");
        var set = Name("set");
        var ranked = Name("zset");
        await Db.HashSetAsync(hash, [new HashEntry("name", "ana")]);
        await Db.SetAddAsync(set, ["x", "y"]);
        await Db.SortedSetAddAsync(ranked, "p1", 1.5);
        foreach (var key in new[] { hash, set, ranked })
        {
            await Db.KeyExpireAsync(key, TimeSpan.FromHours(1));
        }

        var results = new[]
        {
            await ApplyAsync(hash, KeyKind.Hash, KeyChangeKind.HashSet, c => c with { Field = B("name"), OldValue = B("ana"), NewValue = B("bia") }),
            await ApplyAsync(hash, KeyKind.Hash, KeyChangeKind.HashAdd, c => c with { Field = B("city"), NewValue = B("Rio") }),
            await ApplyAsync(set, KeyKind.Set, KeyChangeKind.SetRemove, c => c with { OldValue = B("x"), Length = 2 }),
            await ApplyAsync(ranked, KeyKind.SortedSet, KeyChangeKind.SortedSetScore, c => c with { OldValue = B("p1"), OldScore = 1.5, NewScore = 2 }),
        };

        Assert.All(results, r => Assert.True(r.IsSuccess, r.Error?.Message));
        Assert.Equal("bia", (string?)await Db.HashGetAsync(hash, "name"));
        Assert.Equal(["y"], (await Db.SetMembersAsync(set)).Select(m => (string)m!));
        Assert.Equal(2, await Db.SortedSetScoreAsync(ranked, "p1"));
        foreach (var key in new[] { hash, set, ranked })
        {
            Assert.NotNull(await Db.KeyTimeToLiveAsync(key));
        }
    }

    [Fact]
    public async Task Create_Expiry_AndDelete_CheckTheStateOfTheKey()
    {
        var key = Name("created");

        var created = await ApplyAsync(key, KeyKind.String, KeyChangeKind.Create, c => c with { NewValue = B("v") });
        var again = await ApplyAsync(key, KeyKind.String, KeyChangeKind.Create, c => c with { NewValue = B("w") });
        var expiring = await ApplyAsync(key, KeyKind.String, KeyChangeKind.SetExpiry, c => c with { TtlSeconds = 3600 });
        Assert.NotNull(await Db.KeyTimeToLiveAsync(key));
        var persisted = await ApplyAsync(key, KeyKind.String, KeyChangeKind.RemoveExpiry);
        Assert.Null(await Db.KeyTimeToLiveAsync(key));
        var wrongType = await ApplyAsync(key, KeyKind.List, KeyChangeKind.DeleteKey);
        var deleted = await ApplyAsync(key, KeyKind.String, KeyChangeKind.DeleteKey);

        Assert.True(created.IsSuccess, created.Error?.Message);
        Assert.Equal(ItemEditErrors.ConflictCode, again.Error!.Code);
        Assert.True(expiring.IsSuccess, expiring.Error?.Message);
        Assert.True(persisted.IsSuccess, persisted.Error?.Message);
        Assert.True(wrongType.IsFailure);
        Assert.True(deleted.IsSuccess, deleted.Error?.Message);
        Assert.False(await Db.KeyExistsAsync(key));
    }

    [Fact]
    public async Task BinaryValue_CanBeWritten_AndAReadOnlySessionWritesNothing()
    {
        var key = Name("binary");
        await Db.ListRightPushAsync(key, [new byte[] { 0xFF, 0xFE }]);
        Assert.False(Assert.Single((await ReadAsync(key)).Items).ReadOnly);

        await using var session = await OpenAsync(readOnly: true);
        var result = await Editor.ApplyAsync(session, new KeyChange(Number, B(key), KeyKind.List, KeyChangeKind.DeleteKey), Ct);

        Assert.True(result.IsFailure);
        Assert.True(await Db.KeyExistsAsync(key));
    }

    [Fact]
    public async Task Stream_EntriesAndGroups_AreAddedAndRemoved()
    {
        var key = Name("stream");
        await Db.StreamAddAsync(key, "a", "1");

        var added = await ApplyAsync(key, KeyKind.Stream, KeyChangeKind.StreamAdd, c => c with { NewValue = B("""{"b":"2"}""") });
        var grouped = await ApplyAsync(key, KeyKind.Stream, KeyChangeKind.GroupCreate, c => c with { Field = B("readers"), NewValue = B("0") });
        var read = await ReadAsync(key);

        Assert.True(added.IsSuccess, added.Error?.Message);
        Assert.True(grouped.IsSuccess, grouped.Error?.Message);
        Assert.Equal(2, read.Items.Count);
        Assert.Equal("readers", Encoding.UTF8.GetString(Assert.Single(read.Groups)));

        var removed = await ApplyAsync(key, KeyKind.Stream, KeyChangeKind.StreamRemove, c => c with { Field = read.Items[0].Name });
        var trimmed = await ApplyAsync(key, KeyKind.Stream, KeyChangeKind.StreamTrim, c => c with { Keep = 0 });
        var ungrouped = await ApplyAsync(key, KeyKind.Stream, KeyChangeKind.GroupRemove, c => c with { Field = B("readers") });

        Assert.True(removed.IsSuccess, removed.Error?.Message);
        Assert.True(trimmed.IsSuccess, trimmed.Error?.Message);
        Assert.True(ungrouped.IsSuccess, ungrouped.Error?.Message);
        Assert.Equal(0, await Db.StreamLengthAsync(key));
    }

    [Fact]
    public async Task Rename_NeverOverwritesAnotherKey()
    {
        var key = Name("from");
        var other = Name("other");
        var target = Name("to");
        await Db.StringSetAsync(key, "a");
        await Db.StringSetAsync(other, "b");

        var refused = await ApplyAsync(key, KeyKind.String, KeyChangeKind.Rename, c => c with { NewValue = B(other) });
        var renamed = await ApplyAsync(key, KeyKind.String, KeyChangeKind.Rename, c => c with { NewValue = B(target) });

        Assert.Equal(ItemEditErrors.ConflictCode, refused.Error!.Code);
        Assert.True(renamed.IsSuccess, renamed.Error?.Message);
        Assert.Equal("b", await Db.StringGetAsync(other));
        Assert.Equal("a", await Db.StringGetAsync(target));
    }

    [Fact]
    public async Task EmptyingADatabase_RemovesItsKeys()
    {
        // Database 15 belongs to this test alone: everything in it goes away.
        const int Alone = 15;
        var database = _mux!.GetDatabase(Alone);
        await database.StringSetAsync(_prefix + "flushed", "a");

        var result = await _connector.ContainerAdmin.ApplyAsync(
            _session!, new ContainerAction(ContainerActionKind.EmptyContainer, "catalog/15"), Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.False(await database.KeyExistsAsync(_prefix + "flushed"));
    }
}

/// <summary>The same against Valkey; skipped without <c>MDA_TEST_VALKEY</c>.</summary>
public sealed class ValkeyKeyEditTests : RedisKeyEditTests
{
    private protected override RedisConnector Create() => new ValkeyConnector(TimeProvider.System);

    private protected override string Variable => "MDA_TEST_VALKEY";
}
