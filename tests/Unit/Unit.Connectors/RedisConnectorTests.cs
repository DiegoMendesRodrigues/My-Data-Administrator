using System.Globalization;
using System.Reflection;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Security;
using StackExchange.Redis;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The parts of the Redis connector that need no server (ADR-MDA-024).</summary>
public sealed class RedisConnectorTests
{
    private static readonly BrowseColumn[] Columns =
        [new("key", false, BrowseValueKind.Text), new("type", false, BrowseValueKind.Text), new("ttl_seconds", false, BrowseValueKind.Integer)];

    private static ConnectionOptions Options(string endpoint, string? database = null, string? password = null) =>
        new(endpoint, database, null, password is null ? null : new SecretLease(password.ToCharArray()), false, true, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    private static DataPageQuery Page(IReadOnlyList<BrowseSort>? sort = null, IReadOnlyList<BrowseFilter>? filters = null, int offset = 0) =>
        new(RedisObjectId.Keys(3), Columns, sort ?? [], filters ?? [], 50, null, offset);

    [Fact]
    public void BrowsePage_IsAValidScan_WithOneExtraRow()
    {
        var built = new RedisBrowseProvider().BuildPageCommand(Page(offset: 100));

        var parsed = KeyValueCommand.Parse(built.Value.Text);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(("*", 3, 100, 51), (parsed.Value.Argument, parsed.Value.Database, parsed.Value.Skip, parsed.Value.Limit));
    }

    [Fact]
    public void Filters_AreEscapedGlobs_AndValuesNeverStructure()
    {
        var provider = new RedisBrowseProvider();
        var hostile = "a*b[\"],\"del\":\"x";

        var contains = KeyValueCommand.Parse(provider.BuildPageCommand(Page(filters: [new BrowseFilter("key", BrowseOperator.Contains, hostile)])).Value.Text);
        var starts = KeyValueCommand.Parse(provider.BuildPageCommand(Page(filters: [new BrowseFilter("key", BrowseOperator.StartsWith, "user:")])).Value.Text);
        var typed = KeyValueCommand.Parse(provider.BuildPageCommand(Page(filters: [new BrowseFilter("type", BrowseOperator.Equals, "Hash")])).Value.Text);

        Assert.True(contains.IsSuccess, contains.Error?.Message);
        Assert.Equal("*a\\*b\\[\"\\],\"del\":\"x*", contains.Value.Argument);
        Assert.Equal("user:*", starts.Value.Argument);
        Assert.Equal("hash", typed.Value.Type);
    }

    [Fact]
    public void SortAndOtherFilters_AreRefused_AsIsExport()
    {
        var provider = new RedisBrowseProvider();

        Assert.True(provider.BuildPageCommand(Page(sort: [new BrowseSort("key", true)])).IsFailure);
        Assert.True(provider.BuildPageCommand(Page(filters: [new BrowseFilter("ttl_seconds", BrowseOperator.Greater, 5L)])).IsFailure);
        Assert.True(provider.BuildReadAllCommand(Page()).IsFailure);
    }

    [Fact]
    public void ObjectIds_RoundTrip()
    {
        Assert.True(RedisObjectId.TryParseDatabase(RedisObjectId.Database(7), out var db));
        Assert.Equal(7, db);
        Assert.True(RedisObjectId.TryParseKeys(RedisObjectId.Keys(15), out db));
        Assert.False(RedisObjectId.TryParseKeys("table/999", out _));
        Assert.False(RedisObjectId.TryParseKeys("table/-1", out _));
    }

    [Fact]
    public void Text_ShowsUtf8_AndHexForBinary()
    {
        Assert.Equal("olá", RedisQueryExecutor.Text("olá"));
        Assert.Equal("0xFF00", RedisQueryExecutor.Text(new byte[] { 0xFF, 0x00 }));
        Assert.Null(RedisQueryExecutor.Text(RedisValue.Null));
    }

    [Theory]
    [InlineData(null, 5, 3, new[] { "k0005", "k0006", "k0007" }, 3)]
    [InlineData(null, 600, 700, null, 700)]
    [InlineData(null, 2_000, 10, new string[0], 0)]
    [InlineData("hash", 1, 2, new[] { "k0003", "k0005" }, 500)]
    public async Task Scan_WithoutATypeFilter_AsksTheTypeOfThePageOnly(string? type, int skip, int limit, string[]? expected, int typeCalls)
    {
        // 1,300 keys, listed backwards; the odd ones are hashes.
        var server = DispatchProxy.Create<IServer, RedisProxy>();
        var database = DispatchProxy.Create<IDatabase, RedisProxy>();

        var (_, rows, _) = await RedisQueryExecutor.ScanAsync(
            server, database, 0, new KeyValueCommand(KeyValueCommandKind.Scan, "*", null, type, skip, limit), TestContext.Current.CancellationToken);

        Assert.Equal(expected ?? [.. Enumerable.Range(skip, limit).Select(RedisProxy.Key)], rows.Select(r => (string)r[0]!));
        Assert.All(rows, r => Assert.Equal(RedisProxy.TypeOf((string)r[0]!).ToString().ToLowerInvariant(), r[1]));
        Assert.Equal(typeCalls, ((RedisProxy)(object)database).TypeCalls);
    }

    /// <summary>The three commands a scan sends, over fixed keys.</summary>
    public class RedisProxy : DispatchProxy
    {
        public int TypeCalls { get; private set; }

        public static string Key(int number) => "k" + number.ToString("D4", CultureInfo.InvariantCulture);

        public static RedisType TypeOf(string key) => int.Parse(key.AsSpan(1), CultureInfo.InvariantCulture) % 2 == 1 ? RedisType.Hash : RedisType.String;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod!.Name)
            {
                case nameof(IServer.KeysAsync):
                    return Enumerable.Range(0, 1_300).Reverse().Select(n => (RedisKey)Key(n)).ToAsyncEnumerable();
                case nameof(IDatabase.KeyTypeAsync):
                    TypeCalls++;
                    return Task.FromResult(TypeOf(((RedisKey)args![0]!).ToString()));
                case nameof(IDatabase.KeyTimeToLiveAsync):
                    return Task.FromResult<TimeSpan?>(null);
                default:
                    throw new NotSupportedException(targetMethod.Name);
            }
        }
    }

    [Fact]
    public void Configuration_RefusesUrlsAndCredentialsInTheAddress()
    {
        Assert.Equal("redis.endpoint_invalid", RedisConnectionFactory.BuildConfiguration(Options("redis://:pw@host")).Error!.Code);
        Assert.Equal("redis.endpoint_invalid", RedisConnectionFactory.BuildConfiguration(Options("user@host")).Error!.Code);
        Assert.Equal("redis.endpoint_invalid", RedisConnectionFactory.BuildConfiguration(Options("host:99999")).Error!.Code);
        Assert.Equal("redis.endpoint_required", RedisConnectionFactory.BuildConfiguration(Options(" ")).Error!.Code);
        Assert.Equal("redis.database_invalid", RedisConnectionFactory.BuildConfiguration(Options("host", "300")).Error!.Code);
        Assert.Null(RedisConnectionFactory.BuildConfiguration(Options("host", "editorbancodadosredis")).Value.Database);

        var ok = RedisConnectionFactory.BuildConfiguration(Options("a:1234,b", "4", "secret"));

        Assert.True(ok.IsSuccess, ok.Error?.Message);
        Assert.Equal(2, ok.Value.Configuration.EndPoints.Count);
        Assert.Equal((4, true), (ok.Value.Database, ok.Value.Configuration.Ssl));
        Assert.DoesNotContain("secret", Options("host", null, "secret").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_AreRefusedByEveryProvider()
    {
        var connector = new RedisConnector(TimeProvider.System);

        Assert.True(connector.DataEditor.BuildDelete(new DataEditTarget("table/0", ["key"], []), ["a"]).IsFailure);
        Assert.True(connector.AdminActions.Build(new MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest(Guid.NewGuid(), default, "table/0")).IsFailure);
    }
}
