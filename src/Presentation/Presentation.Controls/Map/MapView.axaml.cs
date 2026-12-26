using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.Controls.Map;

/// <summary>The map view of a result (RF-MDA-038, ADR-MDA-079).</summary>
public partial class MapView : UserControl
{
    /// <summary>Creates the view.</summary>
    public MapView() => InitializeComponent();

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Drawing.Zoom(1.5);

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Drawing.Zoom(1 / 1.5);

    private void OnZoomFit(object? sender, RoutedEventArgs e) => Drawing.FitToView();

    private async void OnSaveClickAsync(object? sender, RoutedEventArgs e)
    {
        if (await FilePickers.SaveAsync("map.png", "png", new FilePickerFileType("PNG") { Patterns = ["*.png"] }) is not { } path)
        {
            return;
        }

        try
        {
            var png = Drawing.RenderPng();
            using var file = new AtomicFile(path);
            await File.WriteAllBytesAsync(file.TemporaryPath, png);
            file.Commit();
            UserNotices.Post(false, Strings.Format(Strings.MapSaved, path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UserNotices.Post(true, Strings.Format(Strings.MapSaveFailed, ex.Message));
        }
    }
}
