using MongoDB.Bson;
using MongoDB.Driver;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.TestSupport;

namespace MyDataAdministrator.IntegrationTests.MongoDb;

/// <summary>Databases, collections, indexes and nested documents against a disposable server (ADR-MDA-096, ADR-MDA-097).</summary>
public abstract class ContainerAdminTests : IAsyncLifetime
{
    private readonly string _database = "mda_" + Guid.NewGuid().ToString("N");
    private IDatabaseSession? _session;
    private MongoClient? _client;
    private string _endpoint = string.Empty;

    private protected abstract MongoDbConnector Connector { get; }

    private protected abstract string Endpoint();

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected IContainerAdminProvider Admin => Connector.ContainerAdmin;

    private string Database => "catalog/" + _database;

    private string Table(string name) => "table/" + _database + "/" + name;

    public async ValueTask InitializeAsync()
    {
        _endpoint = Endpoint();
        _client = new MongoClient("mongodb://" + _endpoint);
        var opened = await Connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(_endpoint, _database, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        Assert.True(opened.IsSuccess, opened.Error?.Message);
        _session = opened.Value;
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

    private async Task DoAsync(ContainerActionKind kind, string objectId, string? name = null, string? definition = null)
    {
        var result = await Admin.ApplyAsync(_session!, new ContainerAction(kind, objectId) { Name = name, Definition = definition }, Ct);
        Assert.True(result.IsSuccess, $"{kind}: {result.Error?.Message}");
    }

    private async Task<string> FailAsync(ContainerActionKind kind, string objectId, string? name = null)
    {
        var result = await Admin.ApplyAsync(_session!, new ContainerAction(kind, objectId) { Name = name }, Ct);
        Assert.True(result.IsFailure, kind.ToString());
        return result.Error!.Code;
    }

    private async Task<List<string>> CollectionsAsync() =>
        await (await _client!.GetDatabase(_database).ListCollectionNamesAsync(cancellationToken: Ct)).ToListAsync(Ct);

    private async Task<List<string>> IndexesAsync(string collection) =>
        [.. (await (await _client!.GetDatabase(_database).GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct))
            .Select(i => i["name"].AsString)];

    [Fact]
    public async Task Database_Collection_AndIndex_AreCreatedRenamedAndRemoved()
    {
        await DoAsync(ContainerActionKind.CreateDatabase, string.Empty, _database, "first");
        await DoAsync(ContainerActionKind.CreateContainer, Database, "items");
        Assert.Equal(ItemEditErrors.RejectedCode, await FailAsync(ContainerActionKind.CreateContainer, Database, "items"));

        await DoAsync(ContainerActionKind.RenameContainer, Table("items"), "goods");
        Assert.Contains("goods", await CollectionsAsync());
        Assert.Equal(ItemEditErrors.RejectedCode, await FailAsync(ContainerActionKind.RenameContainer, Table("goods"), "first"));

        await DoAsync(ContainerActionKind.CreateIndex, Table("goods"), definition: """{"keys":{"code":1},"name":"by_code","unique":true}""");
        Assert.Contains("by_code", await IndexesAsync("goods"));
        await DoAsync(ContainerActionKind.DropIndex, Table("goods") + "/index/by_code");
        Assert.DoesNotContain("by_code", await IndexesAsync("goods"));

        await DoAsync(ContainerActionKind.DropContainer, Table("goods"));
        Assert.Equal(ItemEditErrors.ConflictCode, await FailAsync(ContainerActionKind.DropContainer, Table("goods")));
        await DoAsync(ContainerActionKind.DropDatabase, Database);
        Assert.Equal(ItemEditErrors.ConflictCode, await FailAsync(ContainerActionKind.DropDatabase, Database));
    }

    [Fact]
    public async Task NestedValues_AreChangedWithTheWholeDocument()
    {
        await _client!.GetDatabase(_database).GetCollection<BsonDocument>("people").InsertOneAsync(
            BsonDocument.Parse("""{"_id":1,"address":{"city":"a","zip":"1"},"tags":["x","y"]}"""), cancellationToken: Ct);
        var editor = Connector.DocumentEditor;
        var read = await editor.ReadAsync(_session!, Table("people"), """{"_id":{"$numberInt":"1"}}""", Ct);
        Assert.True(read.IsSuccess, read.Error?.Message);
        var edited = read.Value.Text.Replace("\"a\"", "\"b\"", StringComparison.Ordinal).Replace("\"y\"", "\"z\"", StringComparison.Ordinal);

        var result = await editor.ApplyAsync(
            _session!, Table("people"), new DocumentChange(DocumentChangeKind.Update, read.Value.Text, edited), Ct);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = await _client.GetDatabase(_database).GetCollection<BsonDocument>("people")
            .Find(new BsonDocument("_id", 1)).FirstOrDefaultAsync(Ct);
        Assert.Equal("b", stored["address"]["city"].AsString);
        Assert.Equal("z", stored["tags"][1].AsString);
    }
}

/// <summary>Against MongoDB; skipped without <c>MDA_TEST_MONGODB</c>.</summary>
public sealed class MongoDbContainerAdminTests : ContainerAdminTests
{
    private protected override MongoDbConnector Connector { get; } = new(TimeProvider.System);

    private protected override string Endpoint() => TestServers.ConnectionString("MDA_TEST_MONGODB", "MongoDB container administration");

    [Fact]
    public async Task View_AndValidator_AreWrittenAndReadBack()
    {
        var database = "mda_" + Guid.NewGuid().ToString("N");
        using var client = new MongoClient("mongodb://" + Endpoint());
        var opened = await Connector.ConnectionFactory.OpenAsync(
            new ConnectionOptions(Endpoint(), database, null, null, false, false, TimeSpan.FromSeconds(10), new Dictionary<string, string>()), Ct);
        await using var session = opened.Value;
        async Task DoAsync(ContainerActionKind kind, string id, string? name, string? definition)
        {
            var result = await Admin.ApplyAsync(session, new ContainerAction(kind, id) { Name = name, Definition = definition }, Ct);
            Assert.True(result.IsSuccess, $"{kind}: {result.Error?.Message}");
        }

        async Task<string> ReadAsync(ContainerActionKind kind, string id) =>
            (await Admin.ReadDefinitionAsync(session, new ContainerAction(kind, id), Ct)).Value;

        try
        {
            var catalog = "catalog/" + database;
            var items = "table/" + database + "/items";
            var view = "table/" + database + "/cheap";
            await DoAsync(ContainerActionKind.CreateContainer, catalog, "items", null);
            await DoAsync(ContainerActionKind.CreateView, catalog, "cheap", """{"viewOn":"items","pipeline":[{"$match":{"price":1}}]}""");
            await DoAsync(ContainerActionKind.EditView, view, null, """{"viewOn":"items","pipeline":[{"$match":{"price":2}}]}""");
            Assert.Contains("2", await ReadAsync(ContainerActionKind.EditView, view), StringComparison.Ordinal);

            await DoAsync(ContainerActionKind.EditValidator, items, null, """{"validator":{"price":{"$gt":0}}}""");
            Assert.Contains("$gt", await ReadAsync(ContainerActionKind.EditValidator, items), StringComparison.Ordinal);
            await DoAsync(ContainerActionKind.DropContainer, view, null, null);
        }
        finally
        {
            await client.DropDatabaseAsync(database, Ct);
        }
    }
}

/// <summary>Against FerretDB, on what it accepts; skipped without <c>MDA_TEST_FERRETDB</c>.</summary>
public sealed class FerretDbContainerAdminTests : ContainerAdminTests
{
    private protected override MongoDbConnector Connector { get; } = new FerretDbConnector(TimeProvider.System);

    private protected override string Endpoint()
    {
        var endpoint = Environment.GetEnvironmentVariable("MDA_TEST_FERRETDB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(endpoint), "MDA_TEST_FERRETDB is not set: no FerretDB server.");
        return endpoint!;
    }
}
