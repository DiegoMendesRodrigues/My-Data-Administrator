using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The window "customize filters" of a result grid (ADR-MDA-057).</summary>
public partial class ResultFilterWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ResultFilterWindow() => InitializeComponent();

    private async void OnApplyAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ResultFilterViewModel model)
        {
            await model.ApplyCommand.ExecuteAsync(null);
        }

        Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
