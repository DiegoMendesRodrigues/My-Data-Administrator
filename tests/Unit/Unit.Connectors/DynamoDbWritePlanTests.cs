using Amazon.DynamoDBv2.Model;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.DynamoDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The requests of the DynamoDB writes (ADR-MDA-102).</summary>
public sealed class DynamoDbWritePlanTests
{
    [Fact]
    public void DynamoDbJson_KeepsEveryType()
    {
        const string Text =
            """{"s":{"S":"a"},"n":{"N":"1.50"},"b":{"B":"AQI="},"f":{"BOOL":false},"z":{"NULL":true},"ss":{"SS":["a"]},"ns":{"NS":["1"]},"bs":{"BS":["AQ=="]},"l":{"L":[{"S":"x"}]},"m":{"M":{"k":{"N":"2"}}},"el":{"L":[]},"em":{"M":{}}}""";

        Assert.Equal(Text, DynamoDbJson.Write(DynamoDbJson.Read(Text)!, indented: false));
    }

    [Theory]
    [InlineData("""{"a":1}""")]
    [InlineData("""{"a":{"N":"x"}}""")]
    [InlineData("""{"a":{"S":"1","N":"1"}}""")]
    [InlineData("""{"a":{"SS":[]}}""")]
    [InlineData("""[]""")]
    public void AnythingElse_IsNotAnItem(string text) => Assert.Null(DynamoDbJson.Read(text));

    [Fact]
    public void AnUpdate_ChangesAndGuardsOnlyWhatChanged()
    {
        var original = DynamoDbJson.Read("""{"id":{"S":"a"},"n":{"N":"1"},"old":{"S":"x"},"same":{"S":"y"}}""")!;
        var edited = DynamoDbJson.Read("""{"id":{"S":"a"},"n":{"N":"2"},"same":{"S":"y"},"new":{"S":"z"}}""")!;

        var expression = DynamoDbDocumentEditor.Expression(
            DocumentChangeKind.Update, "id", original, edited,
            [new("n", "", ""), new("old", "", null), new("new", null, "")]);

        Assert.Equal("attribute_exists(#k) AND #a0 = :o0 AND #a1 = :o1 AND attribute_not_exists(#a2)", expression.Condition);
        Assert.Equal("SET #a0 = :n0, #a2 = :n2 REMOVE #a1", expression.Update);
        Assert.Equal("id", expression.Names["#k"]);
    }

    [Theory]
    [InlineData(ContainerActionKind.CreateContainer, "", "a b", """{"partition_key":{"name":"id","type":"S"}}""")]
    [InlineData(ContainerActionKind.CreateContainer, "", "items", """{"partition_key":{"name":"id","type":"X"}}""")]
    [InlineData(ContainerActionKind.CreateContainer, "", "items", """{"partition_key":{"name":"id","type":"S"},"read_capacity":1}""")]
    [InlineData(ContainerActionKind.AlterContainer, "table/items", null, """{"deletion_protection":true,"ttl":{}}""")]
    [InlineData(ContainerActionKind.CreateIndex, "table/items", null, """{"name":"ix"}""")]
    public void WhatMustNotBeSent_IsRefused(ContainerActionKind kind, string objectId, string? name, string? definition) =>
        Assert.True(DynamoDbContainerAdmin.Build(new ContainerAction(kind, objectId) { Name = name, Definition = definition }).IsFailure);

    [Fact]
    public void ANewTable_IsBilledOnDemand()
    {
        var request = DynamoDbContainerAdmin.Build(new ContainerAction(ContainerActionKind.CreateContainer, "")
        {
            Name = "items",
            Definition = """{"partition_key":{"name":"id","type":"S"}}""",
        });

        var create = Assert.IsType<CreateTableRequest>(request.Value.Request);
        Assert.Equal("PAY_PER_REQUEST", create.BillingMode.Value);
        Assert.Contains("CreateTable", request.Value.Text, StringComparison.Ordinal);
    }
}
