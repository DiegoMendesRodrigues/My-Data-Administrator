using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Connectors.Relational;
using MyDataAdministrator.Domain.Databases;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>Dropping objects and editing definitions per dialect (ADR-MDA-093).</summary>
public sealed class ObjectDropTests
{
    private static RelationalAdminBuilder For(AdminFlavor flavor, string? dialect = null) => new(flavor switch
    {
        AdminFlavor.Sqlite => BrowseDialect.Sqlite,
        AdminFlavor.PostgreSql => BrowseDialect.PostgreSql,
        AdminFlavor.DuckDb => BrowseDialect.DuckDb,
        AdminFlavor.SqlServer => BrowseDialect.SqlServer,
        AdminFlavor.Oracle => BrowseDialect.Oracle,
        AdminFlavor.Firebird => BrowseDialect.Firebird,
        AdminFlavor.Db2 => BrowseDialect.Db2,
        _ => BrowseDialect.MySql,
    }, flavor, dialect);

    private static string Id(DatabaseObjectKind kind, params string[] parts) => RelationalObjectId.Create(kind, parts).Value;

    private static AdminActionRequest Drop(string target) => new(Guid.Empty, AdminActionKind.DropObject, target);

    [Theory]
    [InlineData(AdminFlavor.SqlServer, DatabaseObjectKind.Procedure, "DROP PROCEDURE [s].[o]")]
    [InlineData(AdminFlavor.SqlServer, DatabaseObjectKind.Synonym, "DROP SYNONYM [s].[o]")]
    [InlineData(AdminFlavor.MySql, DatabaseObjectKind.Function, "DROP FUNCTION `s`.`o`")]
    [InlineData(AdminFlavor.PostgreSql, DatabaseObjectKind.Sequence, "DROP SEQUENCE \"s\".\"o\"")]
    public void SimpleObjects_AreDroppedWithoutCascade(AdminFlavor flavor, DatabaseObjectKind kind, string expected)
    {
        var script = For(flavor).Build(Drop(Id(kind, "s", "o"))).Value;

        Assert.Equal(expected, script.Text);
        Assert.True(script.Destructive);
        Assert.DoesNotContain("CASCADE", script.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Triggers_NameTheTableOnlyInPostgreSql()
    {
        var id = Id(DatabaseObjectKind.Trigger, "s", "t", "g");

        Assert.Equal("DROP TRIGGER \"g\" ON \"s\".\"t\"", For(AdminFlavor.PostgreSql).Build(Drop(id)).Value.Text);
        Assert.Equal("DROP TRIGGER [s].[g]", For(AdminFlavor.SqlServer).Build(Drop(id)).Value.Text);
    }

    [Fact]
    public void Sequences_ExistInMariaDbButNotInMySql()
    {
        var id = Id(DatabaseObjectKind.Sequence, "s", "q");

        Assert.True(For(AdminFlavor.MySql, "mariadb").Build(Drop(id)).IsSuccess);
        Assert.True(For(AdminFlavor.MySql).Build(Drop(id)).IsFailure);
    }

    [Fact]
    public void APostgreSqlRoutine_IsNeverDroppedFromTheNameOfTheInterface()
    {
        var builder = For(AdminFlavor.PostgreSql);
        var id = Id(DatabaseObjectKind.Function, "s", "f(); DROP TABLE t; --");

        Assert.True(builder.Build(Drop(id)).IsFailure);
        var lookup = builder.BuildTargetLookup(Drop(id))!.Value;
        Assert.DoesNotContain("DROP TABLE", lookup.Text, StringComparison.Ordinal);
        Assert.True(lookup.IsReadOnlyIntent);
        Assert.Equal("DROP FUNCTION s.f(integer)", builder.Build(Drop(id), "FUNCTION s.f(integer)").Value.Text);
    }

    [Fact]
    public void Firebird_DropsByNameAlone_AndATriggerWithoutItsTable()
    {
        var builder = For(AdminFlavor.Firebird);

        Assert.Equal("DROP TRIGGER \"G\"", builder.Build(Drop(Id(DatabaseObjectKind.Trigger, "T", "G"))).Value.Text);
        Assert.Equal("DROP DOMAIN \"D\"", builder.Build(Drop(Id(DatabaseObjectKind.DataType, "D"))).Value.Text);
        Assert.Equal("DROP PACKAGE \"P\"", builder.Build(Drop(Id(DatabaseObjectKind.Package, "P"))).Value.Text);
        Assert.Equal("DROP EXTERNAL FUNCTION \"F\"", builder.Build(Drop(Id(DatabaseObjectKind.Function, "F")), "EXTERNAL FUNCTION").Value.Text);
    }

    [Fact]
    public void OracleAndDb2_UseTheirOwnWords()
    {
        Assert.Equal("DROP PUBLIC SYNONYM \"S\"", For(AdminFlavor.Oracle).Build(Drop(Id(DatabaseObjectKind.Synonym, "PUBLIC", "S"))).Value.Text);
        Assert.Equal("DROP MODULE \"A\".\"M\"", For(AdminFlavor.Db2).Build(Drop(Id(DatabaseObjectKind.Package, "A", "M"))).Value.Text);
        Assert.Equal("DROP ALIAS \"A\".\"S\"", For(AdminFlavor.Db2).Build(Drop(Id(DatabaseObjectKind.Synonym, "A", "S"))).Value.Text);
        Assert.Equal(
            "DROP TABLE \"A\".\"Q\"",
            For(AdminFlavor.Db2).Build(new AdminActionRequest(Guid.Empty, AdminActionKind.DropView, Id(DatabaseObjectKind.MaterializedView, "A", "Q"))).Value.Text);
    }

    [Fact]
    public void AnOracleRefresh_KeepsTheNameInsideItsLiteral()
    {
        var request = new AdminActionRequest(Guid.Empty, AdminActionKind.RefreshMaterializedView, Id(DatabaseObjectKind.MaterializedView, "S", "a'b\"c"));

        Assert.Equal("BEGIN DBMS_MVIEW.REFRESH('\"S\".\"a''b\"\"c\"'); END;", For(AdminFlavor.Oracle).Build(request).Value.Text);
    }

    [Fact]
    public void Refresh_IsOnlyForPostgreSqlMaterializedViews()
    {
        var request = new AdminActionRequest(Guid.Empty, AdminActionKind.RefreshMaterializedView, Id(DatabaseObjectKind.MaterializedView, "s", "v"));

        Assert.Equal("REFRESH MATERIALIZED VIEW \"s\".\"v\"", For(AdminFlavor.PostgreSql).Build(request).Value.Text);
        Assert.True(For(AdminFlavor.SqlServer).Build(request).IsFailure);
    }

    [Fact]
    public void EditingADefinition_ReplacesOnlyTheFirstCreate()
    {
        var view = Id(DatabaseObjectKind.View, "s", "v");

        var script = For(AdminFlavor.SqlServer).BuildObjectDefinitionForEdit(view, "-- note\nCREATE VIEW v AS SELECT 'CREATE' AS c").Value;

        Assert.Equal("-- note\nCREATE OR ALTER VIEW v AS SELECT 'CREATE' AS c", script);
    }

    [Fact]
    public void EditingASqliteTrigger_DropsAndCreatesInOneTransaction()
    {
        var id = Id(DatabaseObjectKind.Trigger, "main", "g");

        var script = For(AdminFlavor.Sqlite).BuildObjectDefinitionForEdit(id, "CREATE TRIGGER g AFTER INSERT ON t BEGIN SELECT 1; END").Value;

        Assert.Equal("BEGIN;\nDROP TRIGGER \"main\".\"g\";\nCREATE TRIGGER g AFTER INSERT ON t BEGIN SELECT 1; END;\nCOMMIT;", script);
    }

    [Fact]
    public void EditingAMySqlProcedure_UsesADelimiter()
    {
        var id = Id(DatabaseObjectKind.Procedure, "s", "p");

        var script = For(AdminFlavor.MySql).BuildObjectDefinitionForEdit(id, "CREATE PROCEDURE p() BEGIN SELECT 1; END;").Value;

        Assert.Equal("DROP PROCEDURE `s`.`p`;\nDELIMITER $$\nCREATE PROCEDURE p() BEGIN SELECT 1; END$$\nDELIMITER ;", script);
    }
}
