using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Name and options of a pasted table, with the script before it runs.</summary>
public partial class PasteTableWindow : Window
{
    /// <summary>Creates the window.</summary>
    public PasteTableWindow() => InitializeComponent();

    private async void OnReviewAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PasteTableViewModel paste)
        {
            await paste.PreviewAsync();
        }
    }

    private async void OnPasteAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PasteTableViewModel paste && await paste.PasteAsync())
        {
            Close();
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
