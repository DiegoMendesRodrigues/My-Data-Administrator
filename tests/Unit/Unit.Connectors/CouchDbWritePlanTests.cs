using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.CouchDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The checks of the CouchDB writes (ADR-MDA-099).</summary>
public sealed class CouchDbWritePlanTests
{
    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("_all_docs")]
    [InlineData("_design/..")]
    [InlineData("")]
    public void AnIdThatWouldReachAnotherResource_HasNoPath(string id) => Assert.Null(CouchDbNames.DocumentPath("shop", id));

    [Fact]
    public void AnIdWithSlashes_StaysOneSegment() => Assert.Equal("shop/a%2F..%2Fb", CouchDbNames.DocumentPath("shop", "a/../b"));

    [Theory]
    [InlineData(ContainerActionKind.CreateDatabase, "", "Shop", null)]
    [InlineData(ContainerActionKind.CreateDatabase, "", "_users", null)]
    [InlineData(ContainerActionKind.CreateDatabase, "", "a/b", null)]
    [InlineData(ContainerActionKind.DropDatabase, "table/_users", null, null)]
    [InlineData(ContainerActionKind.DropIndex, "table/shop/index/_all_docs", null, null)]
    [InlineData(ContainerActionKind.DropContainer, "table/shop/view/..", null, null)]
    [InlineData(ContainerActionKind.CreateIndex, "table/shop", null, """{"index":{"fields":[]}}""")]
    [InlineData(ContainerActionKind.CreateIndex, "table/shop", null, """{"index":{"fields":["a"]},"type":"text"}""")]
    [InlineData(ContainerActionKind.EditView, "table/shop/view/x", null, """{"views":{}}""")]
    public void WhatMustNotBeSent_IsRefused(ContainerActionKind kind, string objectId, string? name, string? definition) =>
        Assert.True(CouchDbContainerAdmin.Build(new ContainerAction(kind, objectId) { Name = name, Definition = definition }).IsFailure);

    [Fact]
    public void CreatingADesignDocument_NeverCarriesARevisionOrAnotherId()
    {
        var request = CouchDbContainerAdmin.Build(new ContainerAction(ContainerActionKind.CreateView, "table/shop")
        {
            Name = "reports",
            Definition = """{"_id":"_design/other","_rev":"1-a","views":{}}""",
        });

        Assert.Equal("shop/_design/reports", request.Value.Path);
        Assert.Equal("""{"views":{}}""", request.Value.Body);
    }

    [Fact]
    public void AnUpdate_KeepsIdAndRevision()
    {
        var plan = CouchDbDocumentEditor.Plan(new DocumentChange(
            DocumentChangeKind.Update, """{"_id":"a","_rev":"1-x","n":1}""", """{"_id":"a","_rev":"2-y","n":2}"""));

        Assert.True(plan.IsFailure);
    }
}
