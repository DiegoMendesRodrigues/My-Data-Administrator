using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Schema;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.UnitTests.Application.Fakes;

namespace MyDataAdministrator.UnitTests.Application;

/// <summary>The DDL of a model for a dialect, and the comparison of two structures (RF-MDA-041, RF-MDA-042, ADR-MDA-026).</summary>
public sealed class GenerateSchemaScriptTests
{
    private readonly FakeConnector _connector = new("target");
    private readonly FakePlanner _planner = new();
    private readonly List<(string Kind, string Table, string Source)> _rendered = [];

    public GenerateSchemaScriptTests() =>
        _connector.OnSchemaScript = (change, source) =>
        {
            _rendered.Add((change.GetType().Name, change.Table.Name, source));
            return new SchemaScript([new(change.GetType().Name + " " + change.Table.Name, change.Table.Name, change is DropTableChange)], []);
        };

    private static SchemaTable Table(string name) => new(null, name, [], null, [], [], [], []);

    private static SchemaSnapshot Model(string dialect, params SchemaTable[] tables) => new(dialect, null, null, tables, []);

    private GenerateSchemaScriptUseCase Generate() => new(new FakeConnectorRegistry(_connector), _planner);

    private CompareSchemaUseCase Compare() => new(new FakeConnectorRegistry(_connector), _planner);

    [Fact]
    public void Generate_RendersTheChangesOfThePlanInOrder_WithTheDialectOfTheModelAsSource()
    {
        var a = Table("a");
        var b = Table("b");
        _planner.Create = new SchemaChangePlan([new CreateTableChange(a), new CreateTableChange(b), new AddForeignKeyChange(a, new("fk", ["c"], null, "b", ["id"], "NO ACTION", "NO ACTION"))], []);

        var result = Generate().Execute(Model("postgresql", a, b), "target");

        Assert.True(result.IsSuccess);
        Assert.Equal(["CreateTableChange a", "CreateTableChange b", "AddForeignKeyChange a"], result.Value.Statements.Select(s => s.Text));
        Assert.All(_rendered, r => Assert.Equal("postgresql", r.Source));
    }

    [Fact]
    public void Generate_KeepsTheNotesOfThePlanAndOfTheDialect()
    {
        _planner.Create = new SchemaChangePlan([new CreateTableChange(Table("a"))], [new("ddl.reference_missing", "a.fk", "missing", true)]);
        _connector.OnSchemaScript = (change, _) => new SchemaScript([new("CREATE", "a", false)], [new("ddl.type_no_equivalent", "a.c", "no", false)]);

        var result = Generate().Execute(Model("postgresql", Table("a")), "target");

        Assert.Equal(["ddl.reference_missing", "ddl.type_no_equivalent"], result.Value.Notes.Select(n => n.Code));
        Assert.True(result.Value.HasBlockingNotes);
    }

    [Fact]
    public void Generate_ReturnsTheFailureOfTheDialect()
    {
        _planner.Create = new SchemaChangePlan([new CreateTableChange(Table("t"))], []);
        _connector.OnSchemaScript = (_, _) => Error.Validation("ddl.name_invalid", "bad");

        Assert.Equal("ddl.name_invalid", Generate().Execute(Model("postgresql", Table("t")), "target").Error!.Code);
    }

    [Fact]
    public void Generate_WithAnUnknownTarget_IsNotFound()
    {
        var result = new GenerateSchemaScriptUseCase(new FakeConnectorRegistry(), _planner).Execute(Model("postgresql"), "nope");

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }

    [Fact]
    public void Compare_RendersThePlanWithTheDialectOfTheCurrentDatabase()
    {
        var desired = Model("postgresql", Table("a"));
        var current = Model("target", Table("b"));
        _planner.Comparison = new SchemaComparison(
            [new(SchemaDifferenceClass.Difference, "table.add", "a", "added", false), new(SchemaDifferenceClass.NotVerifiable, "compare.not_read", "x", "left out", false)],
            new SchemaChangePlan([new CreateTableChange(Table("a")), new DropTableChange(Table("b"))], []));

        var result = Compare().Execute(desired, current);

        Assert.True(result.IsSuccess);
        Assert.Same(desired, _planner.LastCompare!.Value.Desired);
        Assert.Same(current, _planner.LastCompare.Value.Current);
        Assert.Equal(["CreateTableChange a", "DropTableChange b"], result.Value.Script.Statements.Select(s => s.Text));
        Assert.True(result.Value.Script.Statements[1].Destructive);
        Assert.All(_rendered, r => Assert.Equal("postgresql", r.Source));
        Assert.Equal(["table.add", "compare.not_read"], result.Value.Differences.Select(d => d.Code));
        Assert.False(result.Value.HasNoChanges);
    }

    [Fact]
    public void Compare_TurnsEveryBlockingNoteIntoAnIncompatibility()
    {
        _planner.Comparison = new SchemaComparison([new(SchemaDifferenceClass.Difference, "column.alter", "t.c", "changes", false)], new SchemaChangePlan([new CreateTableChange(Table("t"))], []));
        _connector.OnSchemaScript = (_, _) => new SchemaScript([], [new("ddl.alter_column_unsupported", "t.c", "SQLite cannot alter a column.", true), new("ddl.identity_unsupported", "t.d", "warn", false)]);

        var result = Compare().Execute(Model("postgresql"), Model("target"));

        var incompatibility = Assert.Single(result.Value.Differences, d => d.Class == SchemaDifferenceClass.Incompatibility);
        Assert.Equal(("ddl.alter_column_unsupported", "t.c"), (incompatibility.Code, incompatibility.Target));
        Assert.Equal(2, result.Value.Script.Notes.Count);
    }

    [Fact]
    public void Compare_OfTheSameStructure_HasNoChanges()
    {
        var result = Compare().Execute(Model("target"), Model("target"));

        Assert.True(result.Value.HasNoChanges);
        Assert.Empty(result.Value.Script.Statements);
    }

    [Fact]
    public void Compare_WithAnUnknownCurrentDialect_IsNotFound()
    {
        var result = Compare().Execute(Model("target"), Model("nope"));

        Assert.Equal(ErrorCategory.NotFound, result.Error!.Category);
    }
}
