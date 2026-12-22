using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Redis;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;
using StackExchange.Redis;

namespace MyDataAdministrator.IntegrationTests.Redis;

/// <summary>
/// The read-only Redis connector against a disposable server (ADR-MDA-024). <c>MDA_TEST_REDIS</c> is the address of a server
/// without authentication (<c>host:port</c>). The tests use database 9 and flush only it.
/// </summary>
public sealed class RedisConnectorTests : IAsyncLifetime
{
    private const int TestDatabase = 9;
    private readonly RedisConnector _connector = new(TimeProvider.System);
    private string _endpoint = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _endpoint = TestServers.ConnectionString("MDA_TEST_REDIS", "Redis connector");
        await using (var mux = await ConnectionMultiplexer.ConnectAsync(_endpoint + ",allowAdmin=true"))
        {
            await mux.GetServer(mux.GetEndPoints()[0]).FlushDatabaseAsync(TestDatabase);
            var db = mux.GetDatabase(TestDatabase);
            await db.StringSetAsync("user:1", "ana", TimeSpan.FromHours(1));
            await db.StringSetAsync("user:2", "bia");
            await db.StringSetAsync("order:1", "x");
            await db.HashSetAsync("profile:1", [new HashEntry("name", "ana"), new HashEntry("city", "Rio")]);
            await db.ListRightPushAsync("queue", ["a", "b", "c"]);
            await db.SetAddAsync("tags", ["x", "y"]);
            await db.SortedSetAddAsync("rank", "p1", 1.5);
            await db.StringSetAsync("bin", new byte[] { 0xFF, 0xFE });
        }

        var opened = await _connector.ConnectionFactory.OpenAsync(Options(), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        await using var mux = await ConnectionMultiplexer.ConnectAsync(_endpoint + ",allowAdmin=true");
        await mux.GetServer(mux.GetEndPoints()[0]).FlushDatabaseAsync(TestDatabase);
    }

    private ConnectionOptions Options() =>
        new(_endpoint, TestDatabase.ToString(System.Globalization.CultureInfo.InvariantCulture), null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());

    private async Task<(string[] Columns, List<IReadOnlyList<object?>> Rows)> RunAsync(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, new DatabaseCommand(text, new Dictionary<string, object?>(), 30, true), null, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        var set = result.Value.ResultSets[0];
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows)
        {
            rows.Add(row);
        }

        return ([.. set.Columns.Select(c => c.Name)], rows);
    }

    [Fact]
    public async Task TestAsync_ReportsTheServerVersion()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options(), Ct);

        Assert.True(info.IsSuccess, info.Error?.Message);
        Assert.False(string.IsNullOrEmpty(info.Value.ServerVersion));
    }

    [Fact]
    public async Task Metadata_ListsTheDatabase_ItsKeysTable_AndColumns()
    {
        var provider = _connector.MetadataProvider;
        var roots = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        Assert.Equal("db9", Assert.Single(roots).Name);

        var tables = (await provider.GetChildrenAsync(_session!, new MetadataQuery(roots[0].Id, null, null, 100, null), Ct)).Value;
        Assert.Equal(DatabaseObjectKind.Table, Assert.Single(tables).Kind);

        var columns = (await provider.GetChildrenAsync(_session!, new MetadataQuery(tables[0].Id, null, null, 100, null), Ct)).Value;
        Assert.Equal(["key", "type", "ttl_seconds"], columns.Select(c => c.Name));
    }

    [Fact]
    public async Task Scan_ListsMatchingKeysInOrder_WithTypeAndTtl()
    {
        var (columns, rows) = await RunAsync("""{"scan":"user:*"}""");

        Assert.Equal(["key", "type", "ttl_seconds"], columns);
        Assert.Equal(["user:1", "user:2"], rows.Select(r => (string)r[0]!));
        Assert.Equal("string", rows[0][1]);
        Assert.InRange((long)rows[0][2]!, 3590, 3600);
        Assert.Null(rows[1][2]);
    }

    [Fact]
    public async Task Scan_FiltersByTypeAndPages()
    {
        var hashes = await RunAsync("""{"scan":"*","type":"hash"}""");
        Assert.Equal(["profile:1"], hashes.Rows.Select(r => (string)r[0]!));

        var page = await RunAsync("""{"scan":"*","skip":2,"limit":2}""");
        Assert.Equal(["profile:1", "queue"], page.Rows.Select(r => (string)r[0]!));
    }

    [Theory]
    [InlineData("""{"read":"user:1"}""", "ana")]
    [InlineData("""{"read":"profile:1"}""", "city")]
    [InlineData("""{"read":"queue"}""", "a")]
    [InlineData("""{"read":"tags"}""", "x")]
    [InlineData("""{"read":"rank"}""", "p1")]
    [InlineData("""{"read":"bin"}""", "0xFFFE")]
    public async Task Read_ShowsEveryType(string command, string expected)
    {
        var (_, rows) = await RunAsync(command);

        Assert.Contains(rows, r => r.Any(v => Equals(v, expected)));
    }

    [Fact]
    public async Task Info_ReturnsPropertiesOfASection()
    {
        var (columns, rows) = await RunAsync("""{"info":"keyspace"}""");

        Assert.Equal(["property", "value"], columns);
        Assert.Contains(rows, r => (string?)r[0] == "db9");
    }

    [Theory]
    [InlineData("""{"set":"user:1"}""")]
    [InlineData("""{"scan":"*","del":"user:1"}""")]
    [InlineData("FLUSHALL")]
    public async Task NothingButReadsRuns(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, new DatabaseCommand(text, new Dictionary<string, object?>(), 30, true), null, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(2, (await RunAsync("""{"scan":"user:*"}""")).Rows.Count);
    }

    [Fact]
    public async Task ReadingAMissingKey_IsNotFound()
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, new DatabaseCommand("""{"read":"nope"}""", new Dictionary<string, object?>(), 30, true), null, Ct);

        Assert.Equal("redis.key_not_found", result.Error!.Code);
    }
}
