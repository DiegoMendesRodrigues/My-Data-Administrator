using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Migration;

namespace MyDataAdministrator.UnitTests.Migration;

/// <summary>The order of the tables of a model (RF-MDA-041, ADR-MDA-026): the referenced first, cycles deferred, references outside the model noted.</summary>
public sealed class SchemaPlannerCreateTests
{
    private static SchemaTable Table(string name, params (string Name, string Target)[] references) => new(
        null,
        name,
        [],
        null,
        [],
        [.. references.Select(r => new SchemaForeignKey(r.Name, ["c"], null, r.Target, ["id"], "NO ACTION", "NO ACTION"))],
        [],
        []);

    private static SchemaChangePlan Plan(params SchemaTable[] tables) => new SchemaPlanner().PlanCreate(new SchemaSnapshot("x", null, null, tables, []));

    [Fact]
    public void TablesGoReferencedFirst()
    {
        var plan = Plan(Table("items", ("fk_items_orders", "orders")), Table("orders", ("fk_orders_customers", "customers")), Table("customers"));

        Assert.Equal(["customers", "orders", "items"], plan.Changes.Cast<CreateTableChange>().Select(c => c.Table.Name));
        Assert.All(plan.Changes.Cast<CreateTableChange>(), c => Assert.Empty(c.DeferredForeignKeys));
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void ASelfReferenceStaysInline()
    {
        var plan = Plan(Table("nodes", ("fk_parent", "nodes")));

        Assert.Empty(Assert.IsType<CreateTableChange>(Assert.Single(plan.Changes)).DeferredForeignKeys);
    }

    [Fact]
    public void ACycleDefersTheForeignKeyOfTheFirstTable_AndAddsItAfterTheTables()
    {
        var plan = Plan(Table("a", ("fk_a_b", "b")), Table("b", ("fk_b_a", "a")));

        Assert.Collection(
            plan.Changes,
            c => Assert.Equal(("a", "fk_a_b"), (((CreateTableChange)c).Table.Name, Assert.Single(((CreateTableChange)c).DeferredForeignKeys).Name)),
            c => Assert.Empty(((CreateTableChange)c).DeferredForeignKeys),
            c => Assert.Equal(("a", "fk_a_b"), (((AddForeignKeyChange)c).Table.Name, ((AddForeignKeyChange)c).ForeignKey.Name)));
    }

    [Fact]
    public void AReferenceOutsideTheModel_IsABlockingNote()
    {
        var plan = Plan(Table("orders", ("fk_orders_customers", "customers")));

        var note = Assert.Single(plan.Notes);
        Assert.Equal(("ddl.reference_missing", true, "orders.fk_orders_customers"), (note.Code, note.Blocking, note.Target));
        Assert.Empty(Assert.IsType<CreateTableChange>(Assert.Single(plan.Changes)).DeferredForeignKeys);
    }
}
