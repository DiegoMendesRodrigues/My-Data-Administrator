using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The tree of an estimated plan.</summary>
public sealed partial class PlanView : UserControl
{
    /// <summary>Creates the view.</summary>
    public PlanView() => InitializeComponent();

    private async void OnCopyAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlanViewModel plan && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, plan.Raw);
        }
    }
}
