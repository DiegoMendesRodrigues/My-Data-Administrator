using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.Controls.Map;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.UI.Smoke;

public sealed class MapControlTests
{
    [Fact]
    public Task Dragging_MovesTheShapes_AndZoomingDrawsThemAgain() => HeadlessSession.Current.Dispatch(async Task<bool> () =>
    {
        var square = new SpatialValue(0, Wkb.Write(Geometry.Polygon([[0, 0, 10, 0, 10, 10, 0, 10, 0, 0]])));
        var grid = new ResultGridViewModel(1, new QueryResultPageDto(
            [new QueryColumnDto("id", "int", false), new QueryColumnDto("geom", "geometry", true)], [[1, square]], null, false));
        grid.ShowMapCommand.Execute(null);
        await grid.Map.Loading;
        var map = new MapControl { DataContext = grid.Map };
        var window = new Window { Width = 400, Height = 300, Content = map };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        map.Zoom(0.4);
        var start = Box(map);

        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(230, 130), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(230, 130), MouseButton.Left);

        Assert.Equal(start.Translate(new PixelVector(30, -20)), Box(map));

        map.Zoom(0.5);
        Assert.InRange(Box(map).Width, (start.Width / 2) - 3, (start.Width / 2) + 3);
        window.Close();
        return true;
    }, TestContext.Current.CancellationToken);

    // Where the map draws the shape: whatever is not the background, which fills the corner.
    private static PixelRect Box(MapControl map)
    {
        using var picture = WriteableBitmap.Decode(new MemoryStream(map.RenderPng()));
        using var pixels = picture.Lock();
        var row = new int[pixels.Size.Width];
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1, background = 0;
        for (var y = 0; y < pixels.Size.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels.Address + (y * pixels.RowBytes), row, 0, row.Length);
            background = y == 0 ? row[0] : background;
            for (var x = 0; x < row.Length; x++)
            {
                if (row[x] != background)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        return new PixelRect(left, top, right - left + 1, bottom - top + 1);
    }
}
