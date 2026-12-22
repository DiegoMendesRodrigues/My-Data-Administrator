using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Ajuda, Sobre.</summary>
public partial class AboutWindow : Window
{
    /// <summary>Creates the window.</summary>
    public AboutWindow() => InitializeComponent();

    private async void OnOpenLinkAsync(object? sender, RoutedEventArgs e)
    {
        // Only the fixed addresses of the view model reach the operating system.
        if (sender is Button { Tag: Uri address })
        {
            await Launcher.LaunchUriAsync(address);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
