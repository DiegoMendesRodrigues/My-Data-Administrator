using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CosmosDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The checks of the Cosmos DB writes (ADR-MDA-103).</summary>
public sealed class CosmosDbWritePlanTests
{
    [Theory]
    [InlineData("""{"id":"b","pk":"x"}""")]
    [InlineData("""{"id":"a","pk":"y"}""")]
    [InlineData("""{"id":"a"}""")]
    public void AnUpdate_CannotChangeTheIdOrThePartitionKey(string edited) => Assert.True(CosmosDbDocumentEditor.Target(
        "/pk", JsonNode.Parse("""{"id":"a","pk":"x"}""")!.AsObject(), JsonNode.Parse(edited)!.AsObject()).IsFailure);

    [Theory]
    [InlineData("""{"id":"a","a":{"b":1}}""", """{"id":"a","pk":1}""")]
    [InlineData("""{"id":"a"}""", """{"id":"a"}""")]
    public void TheRowId_HasTheIdAndThePartitionKey(string item, string expected)
    {
        using var document = JsonDocument.Parse(item);
        Assert.Equal(expected, CosmosDbDocumentEditor.WriteRowId("/a/b", document.RootElement));
    }

    [Theory]
    [InlineData(HttpStatusCode.PreconditionFailed, ItemEditErrors.ConflictCode)]
    [InlineData(HttpStatusCode.Conflict, ItemEditErrors.RejectedCode)]
    public void TheStatusOfAWrite_SaysWhatHappened(HttpStatusCode status, string code) =>
        Assert.Equal(code, CosmosDbDocumentEditor.Outcome(status, null, DocumentChangeKind.Update).Error!.Code);

    [Fact]
    public void ANewContainer_Gets400RusUnlessServerless()
    {
        ContainerAction Create(string definition) =>
            new(ContainerActionKind.CreateContainer, "catalog/shop") { Name = "items", Definition = definition };

        Assert.Equal(400, CosmosDbContainerAdmin.Build(Create("""{"partition_key":"/pk"}""")).Value.Throughput);
        Assert.Null(CosmosDbContainerAdmin.Build(Create("""{"partition_key":"/pk","serverless":true}""")).Value.Throughput);
        Assert.True(CosmosDbContainerAdmin.Build(Create("""{"partition_key":"pk"}""")).IsFailure);
        Assert.True(CosmosDbContainerAdmin.Build(Create("""{"partition_key":"/pk","throughput":450}""")).IsFailure);
    }
}
