using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Controls.Diagram;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Grouping window and chart of the grid (RF-MDA-037, ADR-MDA-075).</summary>
public partial class ResultGridView
{
    private void OnAnalysisRequested(object? sender, EventArgs e) => _ = ShowAnalysisAsync();

    private async Task ShowAnalysisAsync()
    {
        if (_model?.Analysis is { } analysis && TopLevel.GetTopLevel(this) is Window owner)
        {
            await analysis.PrepareAsync();
            await new AggregateWindow { DataContext = analysis }.ShowDialog(owner);
        }
    }

    private void OnCellGroup(object? sender, RoutedEventArgs e) => _model?.GroupCommand.Execute(null);

    private void OnCellMap(object? sender, RoutedEventArgs e) => _model?.ShowMapCommand.Execute(null);

    private void OnCellChart(object? sender, RoutedEventArgs e) => _model?.ShowChartCommand.Execute(null);

    private async void OnSaveChartClickAsync(object? sender, RoutedEventArgs e)
    {
        if (_model?.Chart.Model is not { } chart
            || await FilePickers.SaveAsync("chart.png", "png", new FilePickerFileType("PNG") { Patterns = ["*.png"] }) is not { } path)
        {
            return;
        }

        try
        {
            using var file = new AtomicFile(path);
            await File.WriteAllBytesAsync(file.TemporaryPath, DataChart.RenderPng(chart));
            file.Commit();
            UserNotices.Post(false, Strings.Format(Strings.ChartSaved, path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UserNotices.Post(true, Strings.Format(Strings.ChartSaveFailed, ex.Message));
        }
    }
}
