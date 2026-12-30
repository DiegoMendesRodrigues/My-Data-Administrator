using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Connectors.MongoDb;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The checks and commands of the MongoDB container actions (ADR-MDA-096, ADR-MDA-097).</summary>
public sealed class MongoDbContainerAdminPlanTests
{
    private static BuildingBlocks.Result<MongoDbContainerAdmin.Target> Build(
        ContainerActionKind kind, string objectId, string? name = null, string? definition = null) =>
        MongoDbContainerAdmin.Build(new ContainerAction(kind, objectId) { Name = name, Definition = definition });

    [Theory]
    [InlineData(ContainerActionKind.DropDatabase, "catalog/admin", null)]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/config", "x")]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/shop", "system.x")]
    [InlineData(ContainerActionKind.CreateContainer, "catalog/shop", "a$b")]
    [InlineData(ContainerActionKind.RenameContainer, "table/shop/items", "items")]
    [InlineData(ContainerActionKind.DropIndex, "table/shop/items/index/_id_", null)]
    [InlineData(ContainerActionKind.DropContainer, "table/shop/system.users", null)]
    [InlineData(ContainerActionKind.EmptyContainer, "table/shop/items", null)]
    public void WhatMustNotBeSent_IsRefused(ContainerActionKind kind, string objectId, string? name) =>
        Assert.True(Build(kind, objectId, name).IsFailure);

    [Theory]
    [InlineData(ContainerActionKind.CreateIndex, """{"keys":{"a":2}}""")]
    [InlineData(ContainerActionKind.CreateIndex, """{"keys":{"a":1},"weights":{"a":1}}""")]
    [InlineData(ContainerActionKind.CreateView, """{"viewOn":"items","pipeline":[{"$out":"copy"}]}""")]
    [InlineData(ContainerActionKind.CreateView, """{"viewOn":"items","pipeline":[{"$lookup":{"from":"a","pipeline":[{"$merge":"b"}]}}]}""")]
    [InlineData(ContainerActionKind.EditValidator, """{"validator":{"$where":"true"}}""")]
    [InlineData(ContainerActionKind.EditValidator, """{"validator":{},"validationLevel":"none"}""")]
    public void ADefinitionOutsideTheAllowedShape_IsRefused(ContainerActionKind kind, string definition) =>
        Assert.True(Build(kind, kind == ContainerActionKind.CreateView ? "catalog/shop" : "table/shop/items", "v", definition).IsFailure);

    [Fact]
    public void Rename_NeverDropsTheTarget()
    {
        var target = Build(ContainerActionKind.RenameContainer, "table/shop/items", "goods");

        Assert.False(target.Value.Command["dropTarget"].AsBoolean);
    }

    [Fact]
    public void Index_GetsItsNameFromTheKeys()
    {
        var target = Build(ContainerActionKind.CreateIndex, "table/shop/items", definition: """{"keys":{"a":1,"b":-1}}""");

        Assert.Equal("a_1_b_-1", target.Value.Name);
    }
}
