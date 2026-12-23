using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

public sealed class ResultViewsTests
{
    private static ResultGridViewModel Grid() => new(1, new QueryResultPageDto(
        [new QueryColumnDto("id", "INTEGER", false), new QueryColumnDto("nome", "TEXT", true), new QueryColumnDto("criado", "DATETIME", true)],
        [[1L, new string('a', 600), null]],
        null,
        false));

    [Fact]
    public void Columns_CarryTheIconOfTheirType() => Assert.Equal(["Number", "Text", "Calendar"], Grid().ColumnIcons);

    [Fact]
    public void ValuePanel_ShowsTheWholeValueOfTheCurrentCell()
    {
        var grid = Grid();
        grid.SelectedRow = grid.Rows[0];
        grid.CurrentColumn = 1;

        Assert.Equal(600, grid.ValueText.Length);
        Assert.True(grid.Rows[0].Cells[1].Length < 600);
    }

    [Fact]
    public void TextAndRecordViews_AreBuiltOnlyWhenOpen()
    {
        var grid = Grid();
        Assert.Empty(grid.PlainText);
        Assert.Empty(grid.RecordFields);

        grid.SetViewCommand.Execute("text");
        Assert.StartsWith("id\tnome\tcriado\n1\t", grid.PlainText, StringComparison.Ordinal);
        Assert.False(grid.IsGridView);

        grid.SetViewCommand.Execute("record");
        Assert.Equal(["id", "nome", "criado"], grid.RecordFields.Select(f => f.Name));
    }
}
