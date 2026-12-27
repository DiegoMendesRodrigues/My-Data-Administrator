using MyDataAdministrator.Application.Contracts.Projects;

namespace MyDataAdministrator.UnitTests.Application;

public sealed class BookmarkLinesTests
{
    private static (int Line, bool Found) Locate(string[] lines, int stored, string text) =>
        BookmarkLines.Locate(n => lines[n - 1], lines.Length, stored, BookmarkLines.Hash(text));

    [Fact]
    public void Locate_UnmovedLine_IsFoundWhereItWas() => Assert.Equal((2, true), Locate(["a", "b", "c"], 2, "b"));

    [Fact]
    public void Locate_LinesInsertedAbove_FindsTheNearest() => Assert.Equal((4, true), Locate(["x", "y", "a", "  b  ", "b"], 3, "b"));

    [Fact]
    public void Locate_TextGone_KeepsTheNumberInsideTheFile() => Assert.Equal((3, false), Locate(["a", "b", "c"], 9, "z"));
}
