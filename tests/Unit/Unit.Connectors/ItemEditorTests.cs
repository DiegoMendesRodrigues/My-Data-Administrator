using System.Text;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;
using MyDataAdministrator.Connectors.Redis;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The parts of the document and key editors that need no server (ADR-MDA-080, ADR-MDA-081).</summary>
public sealed class ItemEditorTests
{
    private static readonly JsonWriterSettings Canonical = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    [Fact]
    public void CanonicalText_KeepsEveryBsonType()
    {
        var document = EveryType();

        var parsed = MongoDbDocumentEditor.Parse(document.ToJson(Canonical));

        Assert.True(parsed.IsSuccess, parsed.Error?.Message);
        Assert.Equal(document.ToBson(), parsed.Value.ToBson());
    }

    [Theory]
    [InlineData("")]
    [InlineData("[1]")]
    [InlineData("{\"a\":1} {\"b\":2}")]
    [InlineData("{\"a\":1,\"a\":2}")]
    [InlineData("{\"a\":")]
    public void OnlyOneValidDocument_IsAccepted(string text) => Assert.True(MongoDbDocumentEditor.Parse(text).IsFailure);

    [Fact]
    public void Update_SendsOnlyWhatChanged_FilteredByIdAndWhatWasRead()
    {
        const string original = "{\"_id\":{\"$numberInt\":\"1\"},\"same\":\"x\",\"qty\":{\"$numberInt\":\"5\"},\"gone\":null}";
        const string edited = "{\"_id\":{\"$numberInt\":\"1\"},\"same\":\"x\",\"qty\":{\"$numberLong\":\"5\"},\"new\":true}";

        var plan = MongoDbDocumentEditor.Plan(new DocumentChange(DocumentChangeKind.Update, original, edited));

        Assert.True(plan.IsSuccess, plan.Error?.Message);
        Assert.Equal(["qty", "new", "gone"], plan.Value.Fields.Select(f => f.Field));
        Assert.Equal(["qty", "new"], plan.Value.Update!["$set"].AsBsonDocument.Names);
        Assert.Equal(["gone"], plan.Value.Update["$unset"].AsBsonDocument.Names);
        Assert.True(plan.Value.Filter!.Contains("_id"));
        var conditions = plan.Value.Filter["$expr"].ToJson();
        Assert.Contains("\"int\"", conditions, StringComparison.Ordinal);
        Assert.Contains("\"missing\"", conditions, StringComparison.Ordinal);
        Assert.DoesNotContain("$same", conditions, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"_id\":2,\"a\":1}", "mongodb.id_cannot_change")]
    [InlineData("{\"_id\":1,\"a\":1}", "mongodb.no_changes")]
    [InlineData("{\"_id\":1,\"a\":1,\"b.c\":2}", "mongodb.field_not_editable")]
    [InlineData("{\"_id\":1,\"a\":1,\"$x\":2}", "mongodb.field_not_editable")]
    public void Update_RefusesWhatItCannotWriteSafely(string edited, string code)
    {
        var plan = MongoDbDocumentEditor.Plan(new DocumentChange(DocumentChangeKind.Update, "{\"_id\":1,\"a\":1}", edited));

        Assert.Equal(code, plan.Error!.Code);
    }

    [Fact]
    public void Delete_AsksForTheWholeDocumentAsRead()
    {
        var plan = MongoDbDocumentEditor.Plan(new DocumentChange(DocumentChangeKind.Delete, "{\"_id\":1,\"a\":1}", null));

        Assert.Contains("$$ROOT", plan.Value.Filter!.ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    public void RedisValues_AreEditableOnlyAsUtf8UpToOneMegabyte()
    {
        Assert.True(RedisKeyEditor.Editable(Encoding.UTF8.GetBytes("olá")));
        Assert.True(RedisKeyEditor.Editable(null));
        Assert.False(RedisKeyEditor.Editable([0xFF, 0xFE]));
        Assert.False(RedisKeyEditor.Editable(new byte[RedisKeyEditor.MaxValueBytes + 1]));
    }

    private static BsonDocument EveryType() => new()
    {
        { "_id", ObjectId.GenerateNewId() },
        { "double", 1.0 },
        { "nan", double.NaN },
        { "infinity", double.NegativeInfinity },
        { "int", 5 },
        { "long", 5L },
        { "decimal", new BsonDecimal128(Decimal128.Parse("12345678901234567890.1234567890")) },
        { "string", "olá \"mundo\"" },
        { "bool", true },
        { "null", BsonNull.Value },
        { "date", new BsonDateTime(-62_000_000_000_000) },
        { "binary", new BsonBinaryData(new byte[] { 0, 1, 255 }) },
        { "uuid", new BsonBinaryData(Guid.NewGuid(), GuidRepresentation.Standard) },
        { "regex", new BsonRegularExpression("^a.*", "i") },
        { "js", new BsonJavaScript("function() {}") },
        { "jsScope", new BsonJavaScriptWithScope("x", new BsonDocument("x", 1)) },
        { "symbol", BsonSymbolTable.Lookup("s") },
        { "timestamp", new BsonTimestamp(10, 2) },
        { "min", BsonMinKey.Value },
        { "max", BsonMaxKey.Value },
        { "undefined", BsonUndefined.Value },
        { "array", new BsonArray { 1, 1L, "1" } },
        { "nested", new BsonDocument { { "b", 2 }, { "a", 1 } } },
    };
}
