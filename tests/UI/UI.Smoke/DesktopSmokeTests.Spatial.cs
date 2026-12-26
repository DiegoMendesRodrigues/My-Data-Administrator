using Avalonia.Controls;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Diagram;
using MyDataAdministrator.Presentation.Controls.Map;
using MyDataAdministrator.Presentation.Controls.Views;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Preview;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;
using SkiaSharp;

namespace MyDataAdministrator.UI.Smoke;

/// <summary>The value panel and the map of a result (RF-MDA-038, ADR-MDA-078 and 079).</summary>
public sealed partial class DesktopSmokeTests
{
    private static byte[] GeoPackage(Geometry geometry) => [(byte)'G', (byte)'P', 0, 1, 0xE6, 0x10, 0, 0, .. Wkb.Write(geometry)];

    private static byte[] Picture()
    {
        using var bitmap = new SKBitmap(160, 100);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
            using var paint = new SKPaint { Color = SKColors.Gold };
            canvas.DrawCircle(80, 50, 35, paint);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task Values_ShowPicturesAndDocuments_AndShapesShowOnTheMap()
    {
        var path = Path.Combine(_directory, "lugares.gpkg");
        await using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE lugares (id INTEGER PRIMARY KEY, nome TEXT, geom GEOMETRY, foto BLOB, dados TEXT);
                INSERT INTO lugares VALUES (1, 'Sao Paulo', $sp, $png, '{"uf":"SP","ativo":true}'), (2, 'Recife', $re, x'255044462D312E37', NULL),
                    (3, 'Area', $area, x'89504E470D0A1A0A', '<a><b>1</b></a>'), (4, 'Rota', $route, NULL, NULL);
                """;
            command.Parameters.AddWithValue("$sp", GeoPackage(Geometry.Point(-46.63, -23.55)));
            command.Parameters.AddWithValue("$re", GeoPackage(Geometry.Point(-34.9, -8.05)));
            command.Parameters.AddWithValue("$area", GeoPackage(Geometry.Polygon([[-60, -5, -50, -5, -50, -15, -60, -15, -60, -5]])));
            command.Parameters.AddWithValue("$route", GeoPackage(Geometry.Line([-43.2, -22.9, -49.27, -16.68, -47.9, -15.8])));
            command.Parameters.AddWithValue("$png", Picture());
            await command.ExecuteNonQueryAsync(Ct);
        }

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var create = scope.ServiceProvider.GetRequiredService<ICreateConnectionUseCase>();
            Assert.True((await create.ExecuteAsync(new CreateConnectionRequest("lugares", "sqlite", "Local", "None", path, null, null, null, false, false, 15), Ct)).IsSuccess);
        }

        await HeadlessSession.Current.Dispatch(
            async Task<bool> () =>
            {
                var window = Show();
                var shell = (ShellViewModel)window.DataContext!;
                await shell.ConnectPage.OnNavigatedToAsync();
                await shell.ConnectionsPage.Connections.Single().OpenCommand.ExecuteAsync(null);
                var workspace = Assert.IsType<SessionWorkspaceViewModel>(shell.CurrentPage);
                await shell.LastNavigation;
                workspace.Document.SetText("SELECT id, nome, geom, foto, dados FROM lugares ORDER BY id");
                Pump();
                await workspace.ExecuteCommand.ExecuteAsync(null);
                Pump();
                var grid = workspace.ActiveTab.SelectedResult!;
                var view = window.GetVisualDescendants().OfType<ResultGridView>().Single(v => ReferenceEquals(v.DataContext, grid));
                Assert.StartsWith("SRID=4326;POINT(-46.63", grid.Rows[0].Cells[2], StringComparison.Ordinal);

                grid.SelectedRow = grid.Rows[0];
                grid.CurrentColumn = 3;
                Pump();
                var picture = view.GetVisualDescendants().OfType<ImagePreview>().Single();
                await WaitUntilAsync(() => picture.HasPicture);
                Snapshot(window, "50-value-image");

                grid.CurrentColumn = 4;
                Pump();
                Assert.True(grid.Preview.IsJson);
                Snapshot(window, "51-value-json");

                grid.SelectedRow = grid.Rows[1];
                grid.CurrentColumn = 3;
                Pump();
                Assert.True(grid.Preview.IsDocument);
                Snapshot(window, "52-value-document");

                // A truncated picture is a message, not a failure.
                grid.SelectedRow = grid.Rows[2];
                grid.CurrentColumn = 3;
                Pump();
                Assert.Equal(ValueViewMode.Image, grid.Preview.Mode);
                Assert.NotNull(grid.Preview.Notice);
                Snapshot(window, "53-value-broken-image");

                grid.ShowMapCommand.Execute(null);
                await grid.Map.Loading;
                Pump();
                Assert.Equal(4, grid.Map.Shapes.Count);
                Assert.True(grid.Map.IsGeographic);
                var drawing = view.GetVisualDescendants().OfType<MapControl>().Single();
                Assert.True(drawing.IsEffectivelyVisible && drawing.Bounds.Height > 100);
                Snapshot(window, "54-map");

                drawing.SelectAt(drawing.ToScreen(-34.9, -8.05));
                Pump();
                Assert.Same(grid.Rows[1], grid.SelectedRow);
                drawing.FitToView();
                Snapshot(window, "55-map-selected");
                Assert.NotEmpty(drawing.RenderPng());
                Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "MapSaveButton" && b.IsEffectivelyVisible);

                await workspace.ConfirmCloseSessionCommand.ExecuteAsync(null);
                window.Close();
                return true;
            },
            Ct);
    }
}
