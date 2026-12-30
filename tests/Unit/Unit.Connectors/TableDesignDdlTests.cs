using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Connectors.Relational;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The DDL of a designed table by dialect, and the text that never reaches it (ADR-MDA-060).</summary>
public sealed class TableDesignDdlTests
{
    private static DesignTableChange Design(string type = "INT", string? defaultValue = null, string? comment = null)
    {
        var table = new SchemaTable(
            null, "t", [new SchemaColumn("id", type, null, null, null, null, false, defaultValue, false)],
            new SchemaKey(null, ["id"]), [], [], [], []);
        var comments = comment is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["id"] = comment };
        return new DesignTableChange(table, comment, comments, Strict: true);
    }

    private static string Script(BrowseDialect dialect, AdminFlavor flavor, DesignTableChange design) =>
        string.Join(";\n", new RelationalAdminBuilder(dialect, flavor).BuildSchemaScript(design, "x").Value!.Statements.Select(s => s.Text));

    [Fact]
    public void MySql_KeepsTheDescriptionsInCreateTable()
    {
        var text = Script(BrowseDialect.MySql, AdminFlavor.MySql, Design(comment: "o 'id'"));

        Assert.Contains("`id` INT NOT NULL COMMENT 'o ''id'''", text, StringComparison.Ordinal);
        Assert.EndsWith("COMMENT='o ''id'''", text, StringComparison.Ordinal);
    }

    [Fact]
    public void PostgreSql_AddsCommentStatements()
    {
        var text = Script(BrowseDialect.PostgreSql, AdminFlavor.PostgreSql, Design(comment: "chave"));

        Assert.Contains("COMMENT ON TABLE \"t\" IS 'chave'", text, StringComparison.Ordinal);
        Assert.Contains("COMMENT ON COLUMN \"t\".\"id\" IS 'chave'", text, StringComparison.Ordinal);
    }

    [Fact]
    public void MySql_EditsATableInOneStatement()
    {
        var table = new SchemaTable(
            null, "t", [new SchemaColumn("a", "int", null, null, null, null, true, null, false)], null, [], [], [new SchemaIndex("ix", ["a"], false)], []);
        var edit = new EditTableChange(table,
            [new DropIndexChange(table, table.Indexes[0]), new RenameColumnChange(table, "a", "b"), new CreateIndexChange(table, new SchemaIndex("ix", ["b"], true))]);

        var script = new RelationalAdminBuilder(BrowseDialect.MySql, AdminFlavor.MySql).BuildSchemaScript(edit, "x").Value!;

        Assert.Equal("ALTER TABLE `t` DROP INDEX `ix`,\n    RENAME COLUMN `a` TO `b`,\n    ADD UNIQUE INDEX `ix` (`b`)", Assert.Single(script.Statements).Text);
        Assert.True(script.Statements[0].Destructive);
    }

    [Fact]
    public void Sqlite_WritesStrict() => Assert.EndsWith(") STRICT", Script(BrowseDialect.Sqlite, AdminFlavor.Sqlite, Design()), StringComparison.Ordinal);

    [Fact]
    public void SqlServer_BlocksADescription()
    {
        var script = new RelationalAdminBuilder(BrowseDialect.SqlServer, AdminFlavor.SqlServer).BuildSchemaScript(Design(comment: "x"), "x").Value!;

        Assert.True(script.HasBlockingNotes);
    }

    [Fact]
    public void Firebird_AndDb2_DesignATableWithDescriptions()
    {
        var firebird = Script(BrowseDialect.Firebird, AdminFlavor.Firebird, Design(comment: "chave"));
        var db2 = Script(BrowseDialect.Db2, AdminFlavor.Db2, Design(comment: "chave"));

        Assert.StartsWith("CREATE TABLE \"t\"", firebird, StringComparison.Ordinal);
        Assert.Contains("COMMENT ON COLUMN \"t\".\"id\" IS 'chave'", db2, StringComparison.Ordinal);
        Assert.True(new RelationalAdminBuilder(BrowseDialect.Db2, AdminFlavor.Db2).BuildSchemaScript(Design(comment: new string('é', 128)), "x").IsFailure);
    }

    [Fact]
    public void Db2_EditsOnlyWithTheDesigner_AndBlocksWhatNeedsAReorg()
    {
        var builder = new RelationalAdminBuilder(BrowseDialect.Db2, AdminFlavor.Db2);
        var name = new SchemaColumn("name", "VARCHAR(10)", null, null, null, null, true, null, false);
        var table = new SchemaTable("S", "t", [name], null, [], [], [], []);
        EditTableChange Edit(SchemaColumn after) => new(table, [new AlterColumnChange(table, name, after, false)]);

        var wider = builder.BuildSchemaScript(Edit(name with { NativeType = "VARCHAR(20)" }), "x").Value!;
        var required = builder.BuildSchemaScript(Edit(name with { IsNullable = false }), "x").Value!;
        var index = builder.BuildSchemaScript(new EditTableChange(table, [new CreateIndexChange(table, new SchemaIndex("ix", ["name"], false))]), "x").Value!;

        Assert.False(wider.HasBlockingNotes);
        Assert.Contains("SET DATA TYPE VARCHAR(20)", Assert.Single(wider.Statements).Text, StringComparison.Ordinal);
        Assert.True(required.HasBlockingNotes);
        Assert.StartsWith("CREATE INDEX \"S\".\"ix\" ON \"S\".\"t\"", Assert.Single(index.Statements).Text, StringComparison.Ordinal);
        Assert.Equal("ddl.db2_unsupported", builder.BuildSchemaScript(new CreateTableChange(table), "x").Error!.Code);
    }

    [Theory]
    [InlineData("INT); DROP TABLE x; --", null)]
    [InlineData("INT", "1; DROP TABLE x")]
    [InlineData("INT", "1 -- x")]
    [InlineData("INT", "1), \"b\" INT DEFAULT (1")]
    [InlineData("INT", "'open")]
    public void TextThatIsNotATypeOrOneExpressionIsRefused(string type, string? defaultValue)
    {
        var built = new RelationalAdminBuilder(BrowseDialect.PostgreSql, AdminFlavor.PostgreSql).BuildSchemaScript(Design(type, defaultValue), "x");

        Assert.True(built.IsFailure);
    }
}
