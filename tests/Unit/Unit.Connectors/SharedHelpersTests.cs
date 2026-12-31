using System.Text.Json.Nodes;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Connectors.Common;

namespace MyDataAdministrator.UnitTests.Connectors;

/// <summary>The pieces that replaced a copy in each connector.</summary>
public sealed class SharedHelpersTests
{
    [Fact]
    public void ObjectPath_ReadsTheKindAndDecodesEachPart()
    {
        Assert.True(ObjectPath.TryParse("table/a%2Fb/c%20d", "table", out var first, out var second));
        Assert.Equal(("a/b", "c d"), (first, second));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("table")]
    [InlineData("table/a")]
    [InlineData("table/a/")]
    [InlineData("table//b")]
    [InlineData("table/a/b/c")]
    [InlineData("catalog/a/b")]
    public void ObjectPath_RefusesAnotherShape(string? id)
    {
        Assert.False(ObjectPath.TryParse(id, "table", out var first, out var second));
        Assert.Equal((string.Empty, string.Empty), (first, second));
    }

    [Fact]
    public void Changes_ListsOnlyWhatDiffers_AndTellsNullFromMissing()
    {
        var original = JsonNode.Parse("""{"same":1,"changed":"a","removed":null}""")!.AsObject();
        var edited = JsonNode.Parse("""{"same":1,"changed":"b","added":[1]}""")!.AsObject();

        Assert.Equal(
            [
                new DocumentFieldChange("changed", "\"a\"", "\"b\""),
                new DocumentFieldChange("removed", "null", null),
                new DocumentFieldChange("added", null, "[1]"),
            ],
            JsonText.Changes(original, edited));
        Assert.Empty(JsonText.Changes(null, null));
    }

    [Theory]
    [InlineData("((0))", "0")]
    [InlineData("( 1 )", "1")]
    [InlineData("(a) + (b)", "(a) + (b)")]
    [InlineData("(')')", "')'")]
    [InlineData("()", "")]
    [InlineData("(", "(")]
    public void StripOuter_DropsOnlyPairsAroundTheWholeText(string text, string expected) =>
        Assert.Equal(expected, SqlParentheses.StripOuter(text));
}
