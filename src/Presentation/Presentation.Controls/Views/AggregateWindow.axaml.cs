using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The window "group and calculate" of a result grid (ADR-MDA-075).</summary>
public partial class AggregateWindow : Window
{
    /// <summary>Creates the window.</summary>
    public AggregateWindow()
    {
        InitializeComponent();
        // Closing the window gives up what is running.
        Closed += (_, _) => (DataContext as AnalysisViewModel)?.Operation.CancelCommand.Execute(null);
    }

    private async void OnRunAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AnalysisViewModel { Operation.IsRunning: false } model && await model.RunAsync())
        {
            Close();
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
