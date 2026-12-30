using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.Couchbase;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The checks of the Couchbase writes (ADR-MDA-100).</summary>
public sealed class CouchbaseWritePlanTests
{
    private const string Items = "table/mda/app/items";

    [Theory]
    [InlineData(ContainerActionKind.CreateDatabase, "", "..", null)]
    [InlineData(ContainerActionKind.CreateDatabase, "", "a/b", null)]
    [InlineData(ContainerActionKind.CreateDatabase, "", "shop", """{"ramQuotaMB":1}""")]
    [InlineData(ContainerActionKind.CreateSchema, "catalog/mda", "_system", null)]
    [InlineData(ContainerActionKind.DropSchema, "schema/mda/_default", null, null)]
    [InlineData(ContainerActionKind.DropContainer, "table/mda/_system/_query", null, null)]
    [InlineData(ContainerActionKind.CreateIndex, Items, null, """{"name":"x`","fields":["a"]}""")]
    [InlineData(ContainerActionKind.CreateIndex, Items, null, """{"name":"x","fields":[]}""")]
    public void WhatMustNotBeSent_IsRefused(ContainerActionKind kind, string objectId, string? name, string? definition) =>
        Assert.True(CouchbaseContainerAdmin.Build(new ContainerAction(kind, objectId) { Name = name, Definition = definition }).IsFailure);

    [Fact]
    public void AnIndex_QuotesEveryName()
    {
        var request = CouchbaseContainerAdmin.Build(new ContainerAction(ContainerActionKind.CreateIndex, Items)
        {
            Definition = """{"name":"by_a","fields":["a`b","c.d"]}""",
        });

        Assert.Equal("CREATE INDEX `by_a` ON `mda`.`app`.`items`(`a``b`, `c`.`d`)", request.Value.Statement);
    }

    [Fact]
    public void AnUpdate_SendsOnlyWhatChanged_GuardedByTheCas()
    {
        var plan = CouchbaseDocumentEditor.Plan(new DocumentChange(
            DocumentChangeKind.Update, """{"_id":"a","n":1,"old":true,"same":2}""", """{"_id":"a","n":5,"same":2}""")
        { Version = "17" });
        var (statement, parameters) = CouchbaseDocumentEditor.Statement("`b`.`s`.`c`", DocumentChangeKind.Update, plan.Value);

        Assert.Equal(
            "UPDATE `b`.`s`.`c` AS d USE KEYS $k SET d.`n` = $p0 UNSET d.`old` WHERE TOSTRING(META(d).cas) = $cas RETURNING META(d).id",
            statement);
        Assert.Equal("17", parameters["cas"]);
        Assert.Equal("a", parameters["k"]);
    }

    [Theory]
    [InlineData("""{"_id":"b","n":1}""", "17")]
    [InlineData("""{"_id":"a","n":1}""", "17")]
    [InlineData("""{"_id":"a","n":2}""", null)]
    public void AChangedKey_NoChangeOrNoCas_IsRefused(string edited, string? version) =>
        Assert.True(CouchbaseDocumentEditor.Plan(new DocumentChange(DocumentChangeKind.Update, """{"_id":"a","n":1}""", edited) { Version = version }).IsFailure);
}
