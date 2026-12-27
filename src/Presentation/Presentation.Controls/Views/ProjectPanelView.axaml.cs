using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using MyDataAdministrator.Presentation.ViewModels.Projects;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The "Projeto" tab of the left panel.</summary>
public sealed partial class ProjectPanelView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ProjectPanelView() => AvaloniaXamlLoader.Load(this);

    private void OnDoubleTapped(object? sender, TappedEventArgs e) => Open();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ProjectPanelViewModel { SelectedNode.CanOpen: true })
        {
            e.Handled = true;
            Open();
        }
    }

    private void Open()
    {
        if (DataContext is ProjectPanelViewModel panel)
        {
            panel.OpenCommand.Execute(null);
        }
    }

    private async void OnCopyPathAsync(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: ProjectNodeViewModel node } && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(node.Path);
        }
    }
}
