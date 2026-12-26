using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.ViewModels.Map;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Tests;

/// <summary>The map of a result (RF-MDA-038, ADR-MDA-079).</summary>
public sealed class MapViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SpatialValue Point(int srid, double x, double y) => new(srid, Wkb.Write(Geometry.Point(x, y)));

    private static ResultGridViewModel Grid(params object?[] shapes) => new(
        1,
        new QueryResultPageDto(
            [new QueryColumnDto("id", "int", false), new QueryColumnDto("geom", "geometry", true)],
            [.. shapes.Select((s, i) => (IReadOnlyList<object?>)[i, s])],
            null,
            false));

    private static async Task<MapViewModel> ShowAsync(ResultGridViewModel grid)
    {
        Assert.True(grid.HasMapData);
        grid.ShowMapCommand.Execute(null);
        await grid.Map.Loading.WaitAsync(Ct);
        return grid.Map;
    }

    [Fact]
    public async Task GeographicAndWebMercator_ShareTheWorld()
    {
        var map = await ShowAsync(Grid(Point(4326, -46.63, -23.55), Point(3857, 20037508.342789244, 0), null));

        Assert.True(map.IsGeographic);
        Assert.Equal(2, map.Shapes.Count);
        Assert.Equal(180, map.Shapes[1].Geometry.Rings[0][0], 6);
    }

    [Fact]
    public async Task UnknownSystem_IsAPlaneUntilTheUserSaysItIsGeographic()
    {
        var map = await ShowAsync(Grid(Point(0, 500000, 7000000)));
        Assert.False(map.IsGeographic);
        Assert.True(map.HasUnknownSystem);

        map.TreatAsGeographic = true;
        await map.Loading.WaitAsync(Ct);
        Assert.True(map.IsGeographic);
    }

    [Fact]
    public async Task Unreadable_IsCountedAndNotDrawn()
    {
        var map = await ShowAsync(Grid(Point(4326, 1, 2), new SpatialValue(4326, [1, 8, 0, 0, 0]), "<geography>"));

        Assert.Single(map.Shapes);
        Assert.True(map.HasCaveats);
        Assert.Contains("2", map.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherSystems_AreReprojectedByTheServer()
    {
        var grid = Grid(Point(31983, 333000, 7394000));
        var asked = new List<int>();
        grid.Reprojector = (srid, shapes, _) =>
        {
            asked.Add(srid);
            return Task.FromResult(Result<IReadOnlyList<byte[]?>>.Success([Wkb.Write(Geometry.Point(-46.6, -23.5))]));
        };

        var map = await ShowAsync(grid);

        Assert.Equal([31983], asked);
        Assert.True(map.IsGeographic);
        Assert.Equal(-46.6, Assert.Single(map.Shapes).Geometry.Rings[0][0]);
        Assert.Contains("31983", map.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusedReprojection_LeavesTheShapeOnThePlaneWithTheReason()
    {
        var grid = Grid(Point(999999, 1, 2));
        grid.Reprojector = (_, _, _) => Task.FromResult(Result<IReadOnlyList<byte[]?>>.Failure(
            new Error("postgres.query_failed", "no such SRID here", ErrorCategory.Provider)));

        var map = await ShowAsync(grid);

        Assert.False(map.IsGeographic);
        Assert.Single(map.Shapes);
        Assert.Contains("no such SRID here", map.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LatitudeAndLongitudeColumns_AreChosenByName()
    {
        var grid = new ResultGridViewModel(1, new QueryResultPageDto(
            [new QueryColumnDto("id", "int", false), new QueryColumnDto("lng", "double", true), new QueryColumnDto("lat", "double", true)],
            [[1, -46.63, -23.55], [2, 500d, 0d], [3, null, 1d]],
            null,
            false));

        var map = await ShowAsync(grid);

        Assert.True(map.UsesCoordinates);
        Assert.Equal("lat", map.Latitude!.Label);
        Assert.Equal("lng", map.Longitude!.Label);
        Assert.Equal([-46.63, -23.55], Assert.Single(map.Shapes).Geometry.Rings[0]);
    }

    [Fact]
    public async Task ShapesAboveTheLimit_AreNotDrawn()
    {
        var map = await ShowAsync(Grid([.. Enumerable.Range(0, MapViewModel.MaxShapes + 5).Select(_ => (object?)Point(4326, 1, 2))]));

        Assert.Equal(MapViewModel.MaxShapes, map.Shapes.Count);
        Assert.True(map.HasCaveats);
    }

    [Fact]
    public async Task SelectionIsSharedWithTheGrid()
    {
        var grid = Grid(Point(4326, 1, 2), Point(4326, 3, 4));
        var map = await ShowAsync(grid);

        map.SelectedRow = map.Shapes[1].Row;

        Assert.Same(grid.Rows[1], grid.SelectedRow);
        Assert.False(grid.ShowsValuePanel);
    }

    [Fact]
    public void TextResult_HasNoMap() => Assert.False(new ResultGridViewModel(1, new QueryResultPageDto(
        [new QueryColumnDto("name", "text", true)], [["x"]], null, false)).HasMapData);
}
