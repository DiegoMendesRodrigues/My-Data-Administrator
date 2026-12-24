using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Model;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>View of the Model page (RF-MDA-040).</summary>
public partial class ModelView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ModelView()
    {
        InitializeComponent();
        ModelScroll.SizeChanged += (_, _) => FitBody();
        ModelHeader.SizeChanged += (_, _) => FitBody();
    }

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

    // The tree and the diagram end where the page ends; a small window scrolls instead of squeezing them.
    private void FitBody() => ModelBody.Height = Math.Max(320, ModelScroll.Bounds.Height - ModelHeader.Bounds.Height - 16);
}
