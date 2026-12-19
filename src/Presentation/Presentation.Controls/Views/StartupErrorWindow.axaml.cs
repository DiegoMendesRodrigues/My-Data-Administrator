using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Shown instead of the main window when startup cannot continue safely.</summary>
public partial class StartupErrorWindow : Window
{
    /// <summary>Creates the window (designer only).</summary>
    public StartupErrorWindow()
    {
        InitializeComponent();
        CloseButton.Click += OnClose;
    }

    /// <summary>Creates the window with the message to show.</summary>
    public StartupErrorWindow(string message)
        : this() => MessageText.Text = message;

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
