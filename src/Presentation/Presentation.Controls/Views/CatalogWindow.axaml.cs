using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Properties of a catalog object and the form, preview and confirmation of its actions (ADR-MDA-071).</summary>
public partial class CatalogWindow : Window
{
    /// <summary>Creates the window.</summary>
    public CatalogWindow() => InitializeComponent();

    /// <summary>Shows <paramref name="dialog"/> until it is closed or an action ran.</summary>
    public static async Task ShowAsync(Window owner, CatalogDialogViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        var window = new CatalogWindow { DataContext = dialog };
        dialog.Applied += (_, _) => window.Close();
        window.Opened += async (_, _) => await dialog.LoadAsync();
        await window.ShowDialog(owner);
    }

    private async void OnCopyAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CatalogDialogViewModel dialog && Clipboard is { } clipboard)
        {
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, dialog.Script);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
