using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.MongoDb;

/// <summary>
/// The read-only MongoDB connector against a disposable server (ADR-MDA-023). <c>MDA_TEST_MONGODB</c> is the address of a
/// server without authentication (<c>host:port</c>); the tests create and drop their own database.
/// </summary>
public sealed class MongoDbConnectorTests : IAsyncLifetime
{
    private readonly MongoDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N");
    private string _endpoint = string.Empty;
    private IDatabaseSession? _session;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _endpoint = TestServers.ConnectionString("MDA_TEST_MONGODB", "MongoDB connector");
        var client = new MongoClient("mongodb://" + _endpoint);
        var items = client.GetDatabase(_database).GetCollection<BsonDocument>("items");
        await items.InsertManyAsync(
            [
                new BsonDocument { { "name", "ana" }, { "qty", 3 }, { "tags", new BsonArray { "a", "b" } }, { "meta", new BsonDocument("k", 1) } },
                new BsonDocument { { "name", "bia" }, { "qty", 7 } },
                new BsonDocument { { "name", "cid" }, { "qty", 9 }, { "extra", true } },
            ],
            cancellationToken: Ct);
        await items.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("name"), new CreateIndexOptions { Unique = true }), cancellationToken: Ct);
        client.Dispose();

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

        using var client = new MongoClient("mongodb://" + _endpoint);
        await client.DropDatabaseAsync(_database);
    }

    private ConnectionOptions Options() =>
        new(_endpoint, _database, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>());

    private static DatabaseCommand Command(string text) => new(text, new Dictionary<string, object?>(), 30, true);

    [Fact]
    public async Task TestAsync_ReportsTheServerVersion()
    {
        var info = await _connector.ConnectionFactory.TestAsync(Options(), Ct);

        Assert.True(info.IsSuccess, info.Error?.Message);
        Assert.False(string.IsNullOrEmpty(info.Value.ServerVersion));
    }

    [Fact]
    public async Task Metadata_ListsTheDatabase_TheCollection_ItsFieldsAndIndexes()
    {
        var provider = _connector.MetadataProvider;
        var roots = (await provider.GetChildrenAsync(_session!, new MetadataQuery(null, null, null, 100, null), Ct)).Value;
        Assert.Equal(_database, Assert.Single(roots).Name);

        var collections = (await provider.GetChildrenAsync(_session!, new MetadataQuery(roots[0].Id, null, null, 100, null), Ct)).Value;
        var items = Assert.Single(collections);
        Assert.Equal(DatabaseObjectKind.Table, items.Kind);

        var children = (await provider.GetChildrenAsync(_session!, new MetadataQuery(items.Id, null, null, 100, null), Ct)).Value;
        var fields = children.Where(c => c.Kind == DatabaseObjectKind.Column).Select(c => c.Name).ToArray();
        Assert.Equal("_id", fields[0]);
        Assert.Contains("extra", fields);
        Assert.Contains(children, c => c is { Kind: DatabaseObjectKind.Index, Name: "name_1" });
    }

    [Fact]
    public async Task Find_FiltersSortsAndReturnsFieldsAsColumns()
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(
            _session!, Command("""{"find":"items","filter":{"qty":{"$gte":7}},"sort":{"qty":-1},"limit":10}"""), null, Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var set = result.Value.ResultSets[0];
        Assert.Equal(["_id", "name", "qty", "extra"], set.Columns.Select(c => c.Name));
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in set.Rows)
        {
            rows.Add(row);
        }

        Assert.Equal(["cid", "bia"], rows.Select(r => (string)r[1]!));
        Assert.Equal(9L, rows[0][2]);
    }

    [Fact]
    public async Task Count_ReturnsOneNumber()
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command("""{"countDocuments":"items","filter":{"qty":{"$lt":8}}}"""), null, Ct);

        var row = await result.Value.ResultSets[0].Rows.FirstAsync(Ct);
        Assert.Equal(2L, row[0]);
    }

    [Theory]
    [InlineData("""{"insert":"items","documents":[{"a":1}]}""")]
    [InlineData("""{"find":"items","filter":{"$where":"sleep(1000)"}}""")]
    [InlineData("""{"drop":"items"}""")]
    [InlineData("not json")]
    public async Task NothingButReadsRuns(string text)
    {
        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, Command(text), null, Ct);

        Assert.True(result.IsFailure);
        var count = await _connector.QueryExecutor.ExecuteAsync(_session!, Command("""{"countDocuments":"items"}"""), null, Ct);
        Assert.Equal(3L, (await count.Value.ResultSets[0].Rows.FirstAsync(Ct))[0]);
    }

    [Fact]
    public async Task BrowsePage_UsesOffsetAndOneExtraRow()
    {
        var columns = new[] { new BrowseColumn("name", false, BrowseValueKind.Text), new BrowseColumn("qty", false, BrowseValueKind.Integer) };
        var built = _connector.DataBrowser.BuildPageCommand(new DataPageQuery(
            MongoDbObjectId.Collection(_database, "items"), columns, [new BrowseSort("qty", true)],
            [new BrowseFilter("name", BrowseOperator.Contains, "I")], 1, null, 0));
        Assert.True(built.IsSuccess, built.Error?.Message);

        var result = await _connector.QueryExecutor.ExecuteAsync(_session!, built.Value, null, Ct);

        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in result.Value.ResultSets[0].Rows)
        {
            rows.Add(row);
        }

        Assert.Equal(2, rows.Count);
        Assert.Equal("cid", rows[0][1]);
    }
}
