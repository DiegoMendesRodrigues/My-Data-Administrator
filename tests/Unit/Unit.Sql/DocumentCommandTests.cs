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
