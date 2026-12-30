using MongoDB.Bson;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Security;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The parts of the MongoDB connector that need no server (ADR-MDA-023).</summary>
public sealed class MongoDbConnectorTests
{
    private static readonly BrowseColumn[] Columns =
        [new("_id", false, BrowseValueKind.Other), new("name", false, BrowseValueKind.Text), new("qty", false, BrowseValueKind.Integer)];

    private static ConnectionOptions Options(string endpoint, string? user = null, string? password = null) =>
        new(endpoint, "shop", user, password is null ? null : new SecretLease(password.ToCharArray()), false, true, TimeSpan.FromSeconds(5), new Dictionary<string, string>());

    private static DataPageQuery Page(IReadOnlyList<BrowseSort>? sort = null, IReadOnlyList<BrowseFilter>? filters = null, int offset = 0) =>
        new(MongoDbObjectId.Collection("shop", "it/ems"), Columns, sort ?? [], filters ?? [], 50, null, offset);

    [Fact]
    public void AddressOptions_NeverWeakenTheTlsOfTheProfile()
    {
        var required = MongoDbConnectionFactory.BuildSettings(Options("mongodb://db/?tls=true&tlsInsecure=true")).Value;
        Assert.True(required.UseTls);
        Assert.False(required.AllowInsecureTls);

        var optional = MongoDbConnectionFactory.BuildSettings(Options("mongodb://db/?tls=true") with { RequireTls = false }).Value;
        Assert.True(optional.UseTls);
    }

    [Fact]
    public void ObjectIds_RoundTrip_EvenWithSlashes()
    {
        var id = MongoDbObjectId.Collection("sh/op", "it ems");

        Assert.True(MongoDbObjectId.TryParseCollection(id, out var database, out var collection));
        Assert.Equal(("sh/op", "it ems"), (database, collection));
        Assert.False(MongoDbObjectId.TryParseCollection("catalog/x", out _, out _));
    }

    [Fact]
    public void BrowsePage_IsAValidReadCommand_WithOffsetAndOneExtraRow()
    {
        var built = new MongoDbBrowseProvider().BuildPageCommand(Page(offset: 100));

        var parsed = DocumentCommand.Parse(built.Value.Text);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(("shop", "it/ems", 100, 51), (parsed.Value.Database, parsed.Value.Collection, parsed.Value.Skip, parsed.Value.Limit));
        Assert.Equal("""{"_id":1}""", parsed.Value.Sort);
    }

    [Fact]
    public void BrowseFilters_AreValues_NeverStructure()
    {
        var hostile = "\"}},{\"$where\":\"1\"";
        var built = new MongoDbBrowseProvider().BuildPageCommand(Page(
            sort: [new BrowseSort("qty", true)],
            filters:
            [
                new BrowseFilter("name", BrowseOperator.Equals, hostile),
                new BrowseFilter("name", BrowseOperator.Contains, "a.b*"),
                new BrowseFilter("qty", BrowseOperator.GreaterOrEqual, 3L),
                new BrowseFilter("_id", BrowseOperator.Equals, "0123456789abcdef01234567"),
                new BrowseFilter("name", BrowseOperator.IsNull, null),
            ]));

        Assert.True(built.IsSuccess, built.Error?.Message);
        var parsed = DocumentCommand.Parse(built.Value.Text);
        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        var filter = BsonDocument.Parse(parsed.Value.Filter!);
        var and = filter["$and"].AsBsonArray;
        Assert.Equal(5, and.Count);
        Assert.Equal(hostile, and[0]["name"].AsString);
        Assert.Equal("a\\.b\\*", and[1]["name"].AsBsonRegularExpression.Pattern);
        Assert.Equal(3, and[2]["qty"]["$gte"].AsInt32);
        Assert.Equal(new ObjectId("0123456789abcdef01234567"), and[3]["_id"].AsObjectId);
        Assert.True(and[4]["name"].IsBsonNull);
        Assert.Equal("""{"qty":-1}""", parsed.Value.Sort);
    }

    [Fact]
    public void BrowseColumns_MustBeKnown_AndExportIsRefused()
    {
        var provider = new MongoDbBrowseProvider();

        Assert.Equal("browse.column_unknown", provider.BuildPageCommand(Page(sort: [new BrowseSort("nope", false)])).Error!.Code);
        Assert.True(provider.BuildReadAllCommand(Page()).IsFailure);
    }

    [Fact]
    public void Tabulate_UsesFieldsInOrderOfAppearance_AndTextForMixedTypes()
    {
        var documents = new[]
        {
            new BsonDocument { { "_id", 1 }, { "a", "x" }, { "n", 1 }, { "obj", new BsonDocument("k", 1) } },
            new BsonDocument { { "_id", 2 }, { "n", "two" }, { "b", true } },
        };

        var (columns, rows) = MongoDbQueryExecutor.Tabulate(documents);

        Assert.Equal(["_id", "a", "n", "obj", "b"], columns.Select(c => c.Name));
        Assert.Equal(typeof(long), columns[0].ClrType);
        Assert.Equal(typeof(string), columns[2].ClrType);
        Assert.Equal("mixed", columns[2].ProviderType);
        Assert.Equal(["1", "two"], rows.Select(r => (string)r[2]!));
        Assert.Equal("""{ "k" : 1 }""", ((string)rows[0][3]!).Replace("  ", " "));
        Assert.Null(rows[1][1]);
    }

    [Fact]
    public void Settings_RefuseCredentialsInTheAddress_AndKeepThePasswordOutOfIt()
    {
        var atlas = MongoDbConnectionFactory.BuildSettings(Options("cluster0.abc.mongodb.net", "ana", "secret")).Value;
        Assert.Equal(MongoDB.Driver.Core.Configuration.ConnectionStringScheme.MongoDBPlusSrv, atlas.Scheme);
        Assert.True(atlas.UseTls);
        Assert.Equal("mongodb+srv://cluster0.abc.mongodb.net", MongoDbConnectionFactory.AsAtlasAddress("cluster0.abc.mongodb.net:27017"));
        Assert.Equal("ac-x-shard-00-00.abc.mongodb.net", MongoDbConnectionFactory.AsAtlasAddress("ac-x-shard-00-00.abc.mongodb.net"));
        Assert.Equal("mongodb.credentials_in_endpoint", MongoDbConnectionFactory.BuildSettings(Options("mongodb://user:pw@host")).Error!.Code);
        Assert.Equal("mongodb.credentials_in_endpoint", MongoDbConnectionFactory.BuildSettings(Options("user@host")).Error!.Code);
        Assert.Equal("mongodb.endpoint_required", MongoDbConnectionFactory.BuildSettings(Options(" ")).Error!.Code);
        Assert.Equal("mongodb.password_required", MongoDbConnectionFactory.BuildSettings(Options("host", user: "ana")).Error!.Code);

        var ok = MongoDbConnectionFactory.BuildSettings(Options("db1:1234,db2", "ana", "secret"));

        Assert.True(ok.IsSuccess, ok.Error?.Message);
        Assert.Equal(["db1:1234", "db2:27017"], ok.Value.Servers.Select(MongoDbConnectionFactory.ServerName));
        Assert.Equal("[::1]:27017", MongoDbConnectionFactory.ServerName(new MongoDB.Driver.MongoServerAddress("[::1]", 27017)));
        Assert.True(ok.Value.UseTls);
        Assert.Equal("ana", ok.Value.Credential.Username);
        Assert.DoesNotContain("secret", Options("host", "ana", "secret").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_AreRefusedByEveryProvider()
    {
        var connector = new MongoDbConnector(TimeProvider.System);

        Assert.True(connector.DataEditor.BuildInsert(new DataEditTarget("table/a/b", ["x"], []), [new EditValue("x", 1)]).IsFailure);
        Assert.True(connector.AdminActions.Build(new MyDataAdministrator.Application.Contracts.Admin.AdminActionRequest(Guid.NewGuid(), default, "table/a/b")).IsFailure);
    }
}
