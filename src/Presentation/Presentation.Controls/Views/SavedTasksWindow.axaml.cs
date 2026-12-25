using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The saved tasks of a connection (ADR-MDA-071).</summary>
public partial class SavedTasksWindow : Window
{
    private ShellViewModel? _shell;

    /// <summary>Creates the window.</summary>
    public SavedTasksWindow() => InitializeComponent();

    /// <summary>Shows the tasks; opening one goes to the editor or the backup page through <paramref name="shell"/>.</summary>
    public static async Task ShowAsync(Window owner, SavedTasksViewModel tasks, ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var window = new SavedTasksWindow { DataContext = tasks, _shell = shell };
        window.Opened += async (_, _) => await tasks.LoadAsync();
        await window.ShowDialog(owner);
    }

    private void OnOpen(object? sender, RoutedEventArgs e) => _ = OpenAsync();

    private async Task OpenAsync()
    {
        if (DataContext is SavedTasksViewModel { Selected: { } task } tasks && _shell is { } shell)
        {
            Close();
            await shell.OpenTaskAsync(tasks.Workspace, task);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
