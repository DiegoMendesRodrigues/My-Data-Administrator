using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;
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
    public void ReplacingTheIndexingPolicy_KeepsEveryOtherSetting()
    {
        var read = JsonNode.Parse(
            """
            {"id":"items","_etag":"\"1\"","partitionKey":{"paths":["/pk"],"kind":"Hash"},"defaultTtl":60,"analyticalStorageTtl":-1,
             "geospatialConfig":{"type":"Geometry"},"computedProperties":[{"name":"low","query":"SELECT VALUE LOWER(c.name) FROM c"}],
             "indexingPolicy":{"indexingMode":"consistent"}}
            """)!.AsObject();

        var (properties, etag) = CosmosDbContainerAdmin.WithPolicy(read, JsonNode.Parse("""{"indexingMode":"none","automatic":false}""")!.AsObject());

        Assert.Equal("\"1\"", etag);
        Assert.Equal("/pk", properties.PartitionKeyPath);
        Assert.Equal(60, properties.DefaultTimeToLive);
        Assert.Equal(-1, properties.AnalyticalStoreTimeToLiveInSeconds);
        Assert.Equal(GeospatialType.Geometry, properties.GeospatialConfig.GeospatialType);
        Assert.Equal("low", Assert.Single(properties.ComputedProperties).Name);
        Assert.Equal(IndexingMode.None, properties.IndexingPolicy.IndexingMode);
    }

    [Fact]
    public void ChangingAContainer_IsDestructive() => Assert.True(ContainerActions.IsDestructive(ContainerActionKind.AlterContainer));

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
