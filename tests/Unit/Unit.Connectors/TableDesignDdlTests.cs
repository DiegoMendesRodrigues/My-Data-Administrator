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
    public void Sqlite_WritesStrict() => Assert.EndsWith(") STRICT", Script(BrowseDialect.Sqlite, AdminFlavor.Sqlite, Design()), StringComparison.Ordinal);

    [Fact]
    public void SqlServer_BlocksADescription()
    {
        var script = new RelationalAdminBuilder(BrowseDialect.SqlServer, AdminFlavor.SqlServer).BuildSchemaScript(Design(comment: "x"), "x").Value!;

        Assert.True(script.HasBlockingNotes);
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
