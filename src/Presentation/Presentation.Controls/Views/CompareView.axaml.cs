using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Compare;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>View of the Compare page (RF-MDA-042).</summary>
public partial class CompareView : UserControl
{
    /// <summary>Creates the view.</summary>
    public CompareView() => InitializeComponent();

    private async void OnScriptFullScreenAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CompareViewModel model && TopLevel.GetTopLevel(this) is Window owner)
        {
            await ScriptWindow.Create(model.ScriptTitle, model.ScriptText, model.ScriptNotes).ShowDialog(owner);
        }
    }
}
