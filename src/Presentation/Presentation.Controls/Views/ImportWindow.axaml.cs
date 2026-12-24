using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The import of a file, step by step.</summary>
public partial class ImportWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ImportWindow() => InitializeComponent();

    /// <summary>Shows the wizard until it is closed; closing stops a running analysis or import.</summary>
    public static async Task ShowAsync(Window owner, ImportWizardViewModel wizard)
    {
        ArgumentNullException.ThrowIfNull(wizard);
        var window = new ImportWindow { DataContext = wizard };
        window.Closed += (_, _) => wizard.Stop();
        var loading = wizard.LoadAsync();
        await window.ShowDialog(owner);
        await loading;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
