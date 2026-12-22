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

    /// <summary>Creates the window with a message and a way out: the action runs and the window closes.</summary>
    public StartupErrorWindow(string message, string actionText, Action action)
        : this(message)
    {
        ActionButton.Content = actionText;
        ActionButton.IsVisible = true;
        ActionButton.Click += (_, _) =>
        {
            action();
            Close();
        };
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
