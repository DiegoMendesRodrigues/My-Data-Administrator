using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Workspace of an open session.</summary>
public partial class SessionWorkspaceView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SessionWorkspaceView()
    {
        InitializeComponent();

        // Tunnel, so the shortcut wins over the text box inserting a new line.
        SqlEditor.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        var run = e.Key == Key.F5 || (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control));
        if (run && DataContext is SessionWorkspaceViewModel workspace && workspace.ExecuteCommand.CanExecute(null))
        {
            workspace.ExecuteCommand.Execute(null);
            e.Handled = true;
        }
    }
}
