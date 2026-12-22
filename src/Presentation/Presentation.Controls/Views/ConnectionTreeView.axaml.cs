using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The "Conexões" panel.</summary>
public partial class ConnectionTreeView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ConnectionTreeView() => InitializeComponent();

    private ShellViewModel? Shell => TopLevel.GetTopLevel(this)?.DataContext as ShellViewModel;

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        switch ((e.Source as Control)?.DataContext)
        {
            case ConnectionNodeViewModel { IsConnected: true } connection:
                (DataContext as ConnectionTreeViewModel)?.OpenEditorCommand.Execute(connection);
                break;
            case MetadataNodeViewModel node when IsData(node):
                Show(node, openData: true);
                break;
        }
    }

    private async void OnOpenEditorAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && (sender as Control)?.DataContext is ConnectionNodeViewModel node)
        {
            await tree.OpenEditorCommand.ExecuteAsync(node);
        }
    }

    private void OnDisconnect(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ConnectionNodeViewModel { Workspace: { } workspace })
        {
            // A session with unsaved scripts asks first, in its own page.
            Shell?.NavigateCommand.Execute(workspace);
            workspace.CloseCommand.Execute(null);
        }
    }

    // The confirmation, which names the target, is the one of the Conectar page.
    private void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (Shell is { } shell && (sender as Control)?.DataContext is ConnectionNodeViewModel node)
        {
            shell.NavigateCommand.Execute(shell.ConnectPage);
            node.Item.DeleteCommand.Execute(null);
        }
    }

    private void OnOpenData(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MetadataNodeViewModel node)
        {
            Show(node, openData: true);
        }
    }

    private void OnProperties(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MetadataNodeViewModel node)
        {
            Show(node, openData: false);
        }
    }

    private static bool IsData(MetadataNodeViewModel node) =>
        node.Object.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView or DatabaseObjectKind.Collection;

    private void Show(MetadataNodeViewModel node, bool openData)
    {
        if (DataContext is not ConnectionTreeViewModel tree)
        {
            return;
        }

        tree.SelectedItem = node;
        if (tree.ActivateOwner(node) is not { } workspace)
        {
            return;
        }

        if (!openData)
        {
            workspace.ShowProperties = true;
        }
        else if (workspace.OpenDataCommand.CanExecute(null))
        {
            workspace.OpenDataCommand.Execute(null);
        }
    }
}
