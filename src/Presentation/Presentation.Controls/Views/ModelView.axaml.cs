using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Model;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>View of the Model page (RF-MDA-040).</summary>
public partial class ModelView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ModelView() => InitializeComponent();

    private async void OnFullScreenAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ModelViewModel model && TopLevel.GetTopLevel(this) is Window owner)
        {
            await new DiagramWindow { DataContext = model }.ShowDialog(owner);
        }
    }

    private async void OnScriptFullScreenAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ModelViewModel model && TopLevel.GetTopLevel(this) is Window owner)
        {
            await ScriptWindow.Create(model.ScriptTitle, model.ScriptText, model.ScriptNotes).ShowDialog(owner);
        }
    }
}
