using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Engines.Sql;

namespace MyDataAdministrator.UnitTests.Sql;

/// <summary>The read-only JSON command of the MongoDB connector (ADR-MDA-023): what parses, and what the classifier calls a read.</summary>
public sealed class DocumentCommandTests
{
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    [Fact]
    public void Find_ParsesEveryPart()
    {
        var result = DocumentCommand.Parse("""{"find":"items","database":"shop","filter":{"qty":{"$gt":1}},"projection":{"name":1},"sort":{"qty":-1},"skip":5,"limit":20}""");

        Assert.True(result.IsSuccess, result.Error?.Message);
        var command = result.Value;
        Assert.Equal((DocumentCommandKind.Find, "shop", "items", 5, 20), (command.Kind, command.Database, command.Collection, command.Skip, command.Limit));
        Assert.Equal("""{"qty":{"$gt":1}}""", command.Filter);
        Assert.Equal("""{"qty":-1}""", command.Sort);
    }

    [Fact]
    public void Count_AndDefaults()
    {
        var command = DocumentCommand.Parse("""{"countDocuments":"items"}""").Value;

        Assert.Equal(DocumentCommandKind.Count, command.Kind);
        Assert.Equal(DocumentCommand.DefaultLimit, command.Limit);
        Assert.Null(command.Filter);
    }

    [Theory]
    [InlineData("""{"insert":"items"}""")]
    [InlineData("""{"find":"items","update":{}}""")]
    [InlineData("""{"find":"items","filter":{"$where":"1"}}""")]
    [InlineData("""{"find":"items","filter":{"a":{"$or":[{"$function":{}}]}}}""")]
    [InlineData("""{"find":"items","sort":{"$out":1}}""")]
    [InlineData("""{"find":"items","limit":0}""")]
    [InlineData("""{"find":"items","limit":10002}""")]
    [InlineData("""{"find":"items","skip":-1}""")]
    [InlineData("""{"find":"items","filter":[]}""")]
    [InlineData("""{"find":""}""")]
    [InlineData("""{"find":"a","countDocuments":"b"}""")]
    [InlineData("""{"filter":{}}""")]
    [InlineData("""[{"find":"items"}]""")]
    [InlineData("select 1")]
    [InlineData("")]
    public void Anything_ElseIsRefused(string text) => Assert.True(DocumentCommand.Parse(text).IsFailure);

    [Fact]
    public void TheClassifier_CallsOnlyTheValidCommandARead()
    {
        Assert.Equal(StatementIntent.Read, Classifier.Classify("mongodb", """{"find":"items","filter":{}}"""));
        Assert.Equal(StatementIntent.Unknown, Classifier.Classify("mongodb", """{"drop":"items"}"""));
        Assert.Equal(StatementIntent.Unknown, Classifier.Classify("mongodb", "DELETE FROM items"));
    }
}

/// <summary>The read-only JSON command of the Redis connector (ADR-MDA-024).</summary>
public sealed class KeyValueCommandTests
{
    private static readonly ConservativeStatementClassifier Classifier = new(new SqlDialectRegistry());

    [Fact]
    public void Scan_Read_AndInfo_Parse()
    {
        var scan = KeyValueCommand.Parse("""{"scan":"user:*","type":"HASH","database":2,"skip":5,"limit":20}""").Value;
        Assert.Equal((KeyValueCommandKind.Scan, "user:*", 2, "hash", 5, 20), (scan.Kind, scan.Argument, scan.Database, scan.Type, scan.Skip, scan.Limit));

        var read = KeyValueCommand.Parse("""{"read":"user:1"}""").Value;
        Assert.Equal((KeyValueCommandKind.Read, KeyValueCommand.DefaultLimit), (read.Kind, read.Limit));

        Assert.Equal(KeyValueCommandKind.Info, KeyValueCommand.Parse("""{"info":"Memory"}""").Value.Kind);
    }

    [Theory]
    [InlineData("""{"set":"a"}""")]
    [InlineData("""{"scan":"*","read":"a"}""")]
    [InlineData("""{"scan":"*","del":"a"}""")]
    [InlineData("""{"scan":""}""")]
    [InlineData("""{"scan":"*","type":"json"}""")]
    [InlineData("""{"scan":"*","database":256}""")]
    [InlineData("""{"scan":"*","limit":0}""")]
    [InlineData("""{"read":"a","skip":1}""")]
    [InlineData("""{"read":"a","type":"hash"}""")]
    [InlineData("""{"info":"all"}""")]
    [InlineData("""{"info":"keyspace\r\nFLUSHALL"}""")]
    [InlineData("""{"limit":5}""")]
    [InlineData("""["scan"]""")]
    [InlineData("FLUSHALL")]
    public void Anything_ElseIsRefused(string text) => Assert.True(KeyValueCommand.Parse(text).IsFailure);

    [Fact]
    public void TheClassifier_CallsOnlyTheValidCommandARead()
    {
        Assert.Equal(StatementIntent.Read, Classifier.Classify("redis", """{"scan":"*"}"""));
        Assert.Equal(StatementIntent.Unknown, Classifier.Classify("redis", "FLUSHALL"));
        Assert.Equal(StatementIntent.Unknown, Classifier.Classify("redis", """{"set":"a"}"""));
    }
}
