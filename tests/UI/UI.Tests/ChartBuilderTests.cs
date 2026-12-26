using MyDataAdministrator.Presentation.ViewModels.Charts;

namespace MyDataAdministrator.UI.Tests;

public sealed class ChartBuilderTests
{
    private static readonly string[] Columns = ["name", "a", "b"];

    [Fact]
    public void Build_CutsPointsAndSeries_AndSaysSo()
    {
        var columns = Enumerable.Range(0, 13).Select(i => "c" + i).ToArray();
        var rows = Enumerable.Range(0, ChartBuilder.MaxPoints + 1)
            .Select(i => (IReadOnlyList<object?>)columns.Select(_ => (object?)i).ToArray()).ToList();

        var built = ChartBuilder.Build(ChartKind.Line, columns, rows, 0, [.. Enumerable.Range(1, 12)]).Value;

        Assert.Equal(ChartBuilder.MaxPoints, built.Model.Categories.Count);
        Assert.Equal(ChartBuilder.MaxSeries, built.Model.Series.Count);
        Assert.Equal(2, built.Notes.Count);
    }

    [Theory]
    [InlineData(ChartKind.Bar, "text")]
    [InlineData(ChartKind.Scatter, 1)]
    [InlineData(ChartKind.Pie, -1)]
    public void Build_RefusesWhatItCannotDrawHonestly(ChartKind kind, object value)
    {
        List<IReadOnlyList<object?>> rows = [["x", value, 2]];

        Assert.True(ChartBuilder.Build(kind, Columns, rows, 0, [1]).IsFailure);
    }

    [Fact]
    public void Build_KeepsNullsAsGaps_AndAPieHasOneSeries()
    {
        List<IReadOnlyList<object?>> rows = [["x", 1, 2], [null, null, 3]];

        var pie = ChartBuilder.Build(ChartKind.Pie, Columns, rows, 0, [1, 2]).Value;

        Assert.Single(pie.Model.Series);
        Assert.Equal(new double?[] { 1, null }, pie.Model.Series[0].Values);
    }
}
