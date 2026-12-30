using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Cassandra;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The statements of the Cassandra writes (ADR-MDA-101).</summary>
public sealed class CassandraWritePlanTests
{
    private static readonly IReadOnlySet<string> Columns = new HashSet<string> { "id", "name", "qty" };

    [Theory]
    [InlineData(ContainerActionKind.CreateDatabase, "", "a;b", """{"class":"SimpleStrategy","replication_factor":1}""")]
    [InlineData(ContainerActionKind.CreateDatabase, "", "shop", """{"class":"SimpleStrategy","replication_factor":"1}"}""")]
    [InlineData(ContainerActionKind.DropDatabase, "catalog/system_auth", null, null)]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/shop", "t", """{"columns":{"id":"int, x int"},"partition_key":["id"]}""")]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/shop", "t", """{"columns":{"id":"int) WITH x = (1"},"partition_key":["id"]}""")]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/shop", "t", """{"columns":{"id":"int"},"partition_key":["other"]}""")]
    [InlineData(ContainerActionKind.AlterContainer, "table/shop/t", null, """{"add":{"a":"int"},"drop":["b"]}""")]
    public void WhatMustNotBeSent_IsRefused(ContainerActionKind kind, string objectId, string? name, string? definition) =>
        Assert.True(CassandraContainerAdmin.Build(new ContainerAction(kind, objectId) { Name = name, Definition = definition }).IsFailure);

    [Fact]
    public void ATable_QuotesEveryName()
    {
        var statement = CassandraContainerAdmin.Build(new ContainerAction(ContainerActionKind.CreateContainer, "catalog/shop")
        {
            Name = "items",
            Definition = """{"columns":{"id":"uuid","at":"timestamp","m":"map<text, int>"},"partition_key":["id"],"clustering_key":["at"]}""",
        });

        Assert.Equal(
            "CREATE TABLE \"shop\".\"items\" (\"id\" uuid, \"at\" timestamp, \"m\" map<text, int>, PRIMARY KEY ((\"id\"), \"at\"))",
            statement.Value);
    }

    [Fact]
    public void AnUpdate_IsAlwaysConditional()
    {
        var plan = CassandraDocumentEditor.Plan(
            new DocumentChange(DocumentChangeKind.Update, """{"id":1,"name":"a","qty":null}""", """{"id":1,"name":"b","qty":2}"""),
            "\"ks\".\"t\"", ["id"], Columns);

        Assert.Equal(
            "UPDATE \"ks\".\"t\" SET \"name\" = fromJson(?), \"qty\" = fromJson(?) WHERE \"id\" = fromJson(?) IF \"name\" = fromJson(?) AND \"qty\" = null",
            plan.Value.Statement);
        Assert.Equal(["\"b\"", "2", "1", "\"a\""], plan.Value.Values);
    }

    [Theory]
    [InlineData("""{"id":2,"name":"a"}""")]
    [InlineData("""{"id":1,"name":"a","unknown":1}""")]
    public void AChangedKeyOrAnUnknownColumn_IsRefused(string edited) => Assert.True(CassandraDocumentEditor.Plan(
        new DocumentChange(DocumentChangeKind.Update, """{"id":1,"name":"a"}""", edited), "\"ks\".\"t\"", ["id"], Columns).IsFailure);
}
