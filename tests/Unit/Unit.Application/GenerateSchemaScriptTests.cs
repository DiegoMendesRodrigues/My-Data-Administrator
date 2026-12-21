using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The DDL of a model for a dialect: order of the tables, cycles, references outside the model (RF-MDA-041, ADR-MDA-026).</summary>
public sealed class GenerateSchemaScriptTests
{
    private readonly FakeConnector _connector = new("target");
    private readonly List<(string Table, string[] Deferred)> _created = [];
    private readonly List<string> _added = [];

    public GenerateSchemaScriptTests()
    {
        _connector.OnSchemaScript = (change, _) =>
        {
            switch (change)
            {
                case CreateTableChange create:
                    _created.Add((create.Table.Name, [.. create.DeferredForeignKeys.Select(f => f.Name!)]));
                    return new SchemaScript([new("CREATE " + create.Table.Name, create.Table.Name, false)], []);
                case AddForeignKeyChange add:
                    _added.Add(add.Table.Name + "." + add.ForeignKey.Name);
                    return new SchemaScript([new("ALTER " + add.Table.Name, add.Table.Name, false)], []);
                default:
                    return Error.Validation("x", "x");
            }
        };
    }

    private static SchemaTable Table(string name, params (string Name, string Target)[] references) => new(
        null,
        name,
        [],
        null,
        [],
        [.. references.Select(r => new SchemaForeignKey(r.Name, ["c"], null, r.Target, ["id"], "NO ACTION", "NO ACTION"))],
        [],
        []);

    private Result<SchemaScript> Run(params SchemaTable[] tables) =>
        new GenerateSchemaScriptUseCase(new FakeConnectorRegistry(_connector)).Execute(new SchemaSnapshot("source", null, null, tables, []), "target");

    [Fact]
    public void TablesGoReferencedFirst()
    {
        var result = Run(Table("items", ("fk_items_orders", "orders")), Table("orders", ("fk_orders_customers", "customers")), Table("customers"));

        Assert.True(result.IsSuccess);
        Assert.Equal(["customers", "orders", "items"], _created.Select(c => c.Table));
        Assert.Equal(["CREATE customers", "CREATE orders", "CREATE items"], result.Value.Statements.Select(s => s.Text));
        Assert.Empty(_added);
    }

    [Fact]
    public void ASelfReferenceStaysInline()
    {
        var result = Run(Table("nodes", ("fk_parent", "nodes")));

        Assert.True(result.IsSuccess);
        Assert.Equal(("nodes", Array.Empty<string>()), (_created[0].Table, _created[0].Deferred));
        Assert.Empty(_added);
    }

    [Fact]
    public void ACycleDefersTheForeignKeyOfTheFirstTable_AndAddsItAfterTheTables()
    {
        var result = Run(Table("a", ("fk_a_b", "b")), Table("b", ("fk_b_a", "a")));

        Assert.True(result.IsSuccess);
        Assert.Equal(["a", "b"], _created.Select(c => c.Table));
        Assert.Equal(["fk_a_b"], _created[0].Deferred);
        Assert.Empty(_created[1].Deferred);
        Assert.Equal(["a.fk_a_b"], _added);
        Assert.Equal(["CREATE a", "CREATE b", "ALTER a"], result.Value.Statements.Select(s => s.Text));
    }

    [Fact]
    public void AReferenceOutsideTheModel_IsABlockingNote_AndDoesNotReorder()
    {
        var result = Run(Table("orders", ("fk_orders_customers", "customers")));

        Assert.True(result.IsSuccess);
        var note = Assert.Single(result.Value.Notes);
        Assert.Equal(("ddl.reference_missing", true), (note.Code, note.Blocking));
        Assert.Empty(_created[0].Deferred);
    }

    [Fact]
    public void ANoteOfTheDialectIsKept()
    {
        _connector.OnSchemaScript = (change, _) => new SchemaScript([new("CREATE", change.Table.Name, false)], [new("ddl.type_no_equivalent", "t.c", "no", true)]);

        var result = Run(Table("t"));

        Assert.True(result.Value.HasBlockingNotes);
    }

    [Fact]
    public void AFailureOfTheDialectIsReturned()
    {
        _connector.OnSchemaScript = (_, _) => Error.Validation("ddl.name_invalid", "bad");

        var result = Run(Table("t"));

        Assert.Equal("ddl.name_invalid", result.Error!.Code);
    }

    [Fact]
    public void AnUnknownTarget_IsNotFound()
    {
        var result = new GenerateSchemaScriptUseCase(new FakeConnectorRegistry()).Execute(new SchemaSnapshot("source", null, null, [], []), "nope");

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }
}
