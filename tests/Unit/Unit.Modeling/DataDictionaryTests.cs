using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Engines.Modeling;

namespace MyDataAdministrator.UnitTests.Modeling;

public sealed class DataDictionaryTests
{
    private static readonly DictionaryLabels Labels = new(
        "Dictionary", "Column", "Type", "Required", "Default", "Keys", "Foreign keys", "Indexes", "Checks", "Unique", "primary", "generated", "yes", "no", "Warnings");

    private static readonly SchemaSnapshot Snapshot = new("pgsql", null, "shop", [
        new SchemaTable("public", "<script>alert(1)</script>", [new SchemaColumn("a|b", "int", null, null, null, null, false, null, true)],
            new SchemaKey(null, ["a|b"]), [], [], [new SchemaIndex("ix", ["a|b"], false)], [new SchemaCheck(null, "a > 0")]),
    ], [new SchemaWarning("w", "partial", null)]);

    [Fact]
    public void HtmlEscapesEveryName()
    {
        var html = new DataDictionaryService().ToHtml(Snapshot, Labels);

        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("primary, generated", html, StringComparison.Ordinal);
    }

    [Fact]
    public void MarkdownKeepsNamesInsideTheirCells()
    {
        var markdown = new DataDictionaryService().ToMarkdown(Snapshot, Labels);

        Assert.DoesNotContain("<script>", markdown, StringComparison.Ordinal);
        Assert.Contains("| a\\|b | int | yes |", markdown, StringComparison.Ordinal);
        Assert.Contains("a > 0", markdown, StringComparison.Ordinal);
        Assert.Contains("partial", markdown, StringComparison.Ordinal);
    }
}
