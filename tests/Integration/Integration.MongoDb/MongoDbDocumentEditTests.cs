using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.MongoDb;

/// <summary>Writing one document against a disposable server (ADR-MDA-080); skipped without <c>MDA_TEST_MONGODB</c>.</summary>
public sealed class MongoDbDocumentEditTests : IAsyncLifetime
{
    private static readonly JsonWriterSettings Canonical = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    private readonly MongoDbConnector _connector = new(TimeProvider.System);
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N");
    private string _endpoint = string.Empty;
    private IDatabaseSession? _session;
    private MongoClient? _client;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IDocumentEditProvider Editor => _connector.DocumentEditor!;

    private string Collection => "table/" + _database + "/items";

    private IMongoCollection<BsonDocument> Items => _client!.GetDatabase(_database).GetCollection<BsonDocument>("items");

    public async ValueTask InitializeAsync()
    {
        _endpoint = TestServers.ConnectionString("MDA_TEST_MONGODB", "MongoDB document editor");
        _client = new MongoClient("mongodb://" + _endpoint);
        await Items.InsertOneAsync(Seed(), cancellationToken: Ct);
        _session = await OpenAsync(readOnly: false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_database);
            _client.Dispose();
        }
    }

    private async Task<IDatabaseSession> OpenAsync(bool readOnly)
    {
        var opened = await _connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(_endpoint, _database, null, null, readOnly, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        return opened.Value;
    }

    private async Task<BsonDocument> StoredAsync() => await Items.Find(new BsonDocument("_id", 1)).FirstOrDefaultAsync(Ct);

    private async Task<string> ReadTextAsync()
    {
        var read = await Editor.ReadAsync(_session!, Collection, "{\"_id\":{\"$numberInt\":\"1\"}}", Ct);
        Assert.True(read.IsSuccess, read.Error?.Message);
        Assert.Equal(DocumentReadOnlyReason.None, read.Value.ReadOnly);
        return read.Value.Text;
    }

    private Task<MyDataAdministrator.BuildingBlocks.Result<MyDataAdministrator.BuildingBlocks.Unit>> ApplyAsync(DocumentChange change) =>
        Editor.ApplyAsync(_session!, Collection, change, Ct);

    [Fact]
    public async Task Update_ChangesOneField_AndEveryOtherTypeIsKept()
    {
        var before = await StoredAsync();
        var original = await ReadTextAsync();
        var edited = BsonDocument.Parse(original);
        edited["name"] = "bia";

        var result = await ApplyAsync(new DocumentChange(DocumentChangeKind.Update, original, edited.ToJson(Canonical)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var expected = before.DeepClone().AsBsonDocument;
        expected["name"] = "bia";
        Assert.Equal(expected.ToBson(), (await StoredAsync()).ToBson());
    }

    [Fact]
    public async Task Update_OfADocumentThatChanged_IsAConflict_EvenWhenOnlyTheTypeChanged()
    {
        var original = await ReadTextAsync();
        var edited = BsonDocument.Parse(original);
        edited["qty"] = 9;
        await Items.UpdateOneAsync(new BsonDocument("_id", 1), new BsonDocument("$set", new BsonDocument("qty", 5L)), cancellationToken: Ct);

        var result = await ApplyAsync(new DocumentChange(DocumentChangeKind.Update, original, edited.ToJson(Canonical)));

        Assert.Equal(ItemEditErrors.ConflictCode, result.Error!.Code);
        Assert.Equal(BsonType.Int64, (await StoredAsync())["qty"].BsonType);
    }

    [Fact]
    public async Task Collections_AreCreatedAndDropped_AndTheExistenceIsChecked()
    {
        var database = "catalog/" + _database;
        var create = new DocumentChange(DocumentChangeKind.CreateCollection, null, "created");
        var drop = new DocumentChange(DocumentChangeKind.DropCollection, "created", null);
        async Task<List<string>> NamesAsync() => await (await _client!.GetDatabase(_database).ListCollectionNamesAsync(cancellationToken: Ct)).ToListAsync(Ct);

        Assert.True((await Editor.ApplyAsync(_session!, database, create, Ct)).IsSuccess);
        Assert.Contains("created", await NamesAsync());
        Assert.Equal(ItemEditErrors.RejectedCode, (await Editor.ApplyAsync(_session!, database, create, Ct)).Error!.Code);

        Assert.True((await Editor.ApplyAsync(_session!, "table/" + _database + "/created", drop, Ct)).IsSuccess);
        Assert.DoesNotContain("created", await NamesAsync());
        Assert.Equal(ItemEditErrors.ConflictCode, (await Editor.ApplyAsync(_session!, "table/" + _database + "/created", drop, Ct)).Error!.Code);
    }

    [Fact]
    public async Task Delete_NeedsTheDocumentAsRead()
    {
        var original = await ReadTextAsync();
        await Items.UpdateOneAsync(new BsonDocument("_id", 1), new BsonDocument("$set", new BsonDocument("name", "cid")), cancellationToken: Ct);
        var stale = await ApplyAsync(new DocumentChange(DocumentChangeKind.Delete, original, null));

        var fresh = await ApplyAsync(new DocumentChange(DocumentChangeKind.Delete, await ReadTextAsync(), null));

        Assert.Equal(ItemEditErrors.ConflictCode, stale.Error!.Code);
        Assert.True(fresh.IsSuccess, fresh.Error?.Message);
        Assert.Null(await StoredAsync());
    }

    [Fact]
    public async Task Insert_WritesOneDocument_AndARepeatedIdIsRefused()
    {
        var change = new DocumentChange(DocumentChangeKind.Insert, null, "{\"_id\":{\"$numberInt\":\"2\"},\"total\":{\"$numberDecimal\":\"1.10\"}}");

        var first = await ApplyAsync(change);
        var again = await ApplyAsync(change);

        Assert.True(first.IsSuccess, first.Error?.Message);
        Assert.True(again.IsFailure);
        Assert.Equal(2, await Items.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
    }

    [Fact]
    public async Task ReadOnlySession_WritesNothing()
    {
        await using var session = await OpenAsync(readOnly: true);
        var original = await ReadTextAsync();

        var result = await Editor.ApplyAsync(session, Collection, new DocumentChange(DocumentChangeKind.Delete, original, null), Ct);

        Assert.True(result.IsFailure);
        Assert.NotNull(await StoredAsync());
    }

    private static BsonDocument Seed() => new()
    {
        { "_id", 1 },
        { "name", "ana" },
        { "qty", 5 },
        { "long", 5L },
        { "double", 1.0 },
        { "nan", double.NaN },
        { "decimal", new BsonDecimal128(Decimal128.Parse("12345678901234567890.1234567890")) },
        { "bool", true },
        { "null", BsonNull.Value },
        { "date", new BsonDateTime(0) },
        { "binary", new BsonBinaryData(new byte[] { 0, 1, 255 }) },
        { "uuid", new BsonBinaryData(Guid.NewGuid(), GuidRepresentation.Standard) },
        { "oid", ObjectId.GenerateNewId() },
        { "regex", new BsonRegularExpression("^a", "i") },
        { "js", new BsonJavaScript("function() {}") },
        { "timestamp", new BsonTimestamp(10, 2) },
        { "min", BsonMinKey.Value },
        { "max", BsonMaxKey.Value },
        { "array", new BsonArray { 1, 1L, "1" } },
        { "nested", new BsonDocument { { "b", 2 }, { "a", 1 } } },
    };
}
