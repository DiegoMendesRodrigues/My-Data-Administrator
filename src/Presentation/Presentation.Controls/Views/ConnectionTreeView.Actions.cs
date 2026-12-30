using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The menu entries that import, export, compare, model and rename.</summary>
public partial class ConnectionTreeView
{
    private static ConnectionProfileDto? ProfileOf(object? line) => line switch
    {
        ConnectionNodeViewModel connection => connection.Item.Profile,
        MetadataNodeViewModel node => node.Session?.Profile,
        MetadataFolderViewModel folder => folder.Session?.Profile ?? folder.Parent?.Session?.Profile,
        _ => null,
    };

    private static ConnectionNodeViewModel? ConnectionOf(object? sender) => (sender as Control)?.DataContext as ConnectionNodeViewModel;

    private async Task ImportAsync(SessionWorkspaceViewModel workspace, MetadataNodeViewModel? table = null)
    {
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            await ImportWindow.ShowAsync(owner, workspace.ImportWizard(table));
        }
    }

    private async void OnGenerateTableAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { Session: { } workspace } node && TopLevel.GetTopLevel(this) is Window owner)
        {
            await GenerateDataWindow.ShowAsync(owner, workspace.GenerateData(node));
        }
    }

    private async void OnImportConnectionAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && ConnectionOf(sender) is { } node && await tree.EnsureSessionAsync(node) is { } workspace)
        {
            await ImportAsync(workspace);
        }
    }

    private async void OnDebugAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MetadataNodeViewModel { Session: { } session } node && Shell is { } shell)
        {
            await shell.ShowDebugAsync(session, node.Object.Id);
        }
    }

    private async void OnSearchAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ConnectionTreeViewModel tree || Shell is not { } shell)
        {
            return;
        }

        var line = (sender as Control)?.DataContext;
        var workspace = line switch
        {
            ConnectionNodeViewModel connection => await tree.EnsureSessionAsync(connection),
            DatabaseNodeViewModel database => await OpenedAsync(database),
            _ => null,
        };
        if (workspace is not null)
        {
            await shell.ShowSearchAsync(workspace);
        }
    }

    // The session of another database of the server, opened first when needed.
    private static async Task<SessionWorkspaceViewModel?> OpenedAsync(DatabaseNodeViewModel node)
    {
        if (node.Workspace is null)
        {
            await node.ConnectAsync();
        }

        return node.Workspace;
    }

    private async void OnCompareAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && ConnectionOf(sender) is { } node && Shell is { } shell
            && await tree.EnsureSessionAsync(node) is { } workspace)
        {
            await shell.ShowCompareAsync(workspace);
        }
    }

    private async void OnRenameConnectionAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && ConnectionOf(sender) is { } node && TopLevel.GetTopLevel(this) is Window owner
            && await new TextPromptWindow(Strings.RenameConnectionTitle, Strings.RenameConnectionLabel, node.Name,
                n => string.IsNullOrWhiteSpace(n) ? Strings.GroupNameRequired : null).ShowDialog<string?>(owner) is { } name
            && name != node.Name)
        {
            await tree.RenameConnectionAsync(node, name);
        }
    }

    private async void OnFolderModelAsync(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { Parent.Session: { } workspace } && Shell is { } shell)
        {
            await shell.ShowModelAsync(workspace, null);
        }
    }

    private async void OnFolderImportAsync(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { Parent.Session: { } workspace })
        {
            await ImportAsync(workspace);
        }
    }

    private async void OnNodeModelAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { Session: { } workspace } node && Shell is { } shell)
        {
            await shell.ShowModelAsync(workspace, node.Object.Schema, node.Object.Name);
        }
    }

    private async void OnNodeTransferAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { Session: { } workspace } node && Shell is { } shell)
        {
            await shell.ShowBatchTransferAsync(workspace, node.Object.Schema, node.Object.Name);
        }
    }

    private async void OnNodeCompareDataAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { Session: { } workspace } node && Shell is { } shell)
        {
            await shell.ShowDataCompareAsync(workspace, node.Object.Schema, node.Object.Name);
        }
    }

    private async void OnFolderTransferAsync(object? sender, RoutedEventArgs e)
    {
        var folder = Folder(sender);
        if (folder is not null && (folder.Session ?? folder.Parent?.Session) is { } workspace && Shell is { } shell)
        {
            await shell.ShowBatchTransferAsync(workspace, folder.TablesOf?.Object.Name ?? folder.Parent?.Object.Schema);
        }
    }

    private async void OnExportTableAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && NodeOf(sender) is { } node)
        {
            tree.SelectedItem = node;
            if (tree.ActivateOwner(node) is { } workspace)
            {
                await workspace.ExportTableAsync(node);
            }
        }
    }

    private async void OnImportTableAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { Session: { } workspace } node)
        {
            await ImportAsync(workspace, node);
        }
    }

    private async void OnViewColumnAsync(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node && Shell is { } shell && TopLevel.GetTopLevel(this) is Window owner
            && await shell.ShowColumnAsync(node) is { } table)
        {
            var draft = table.DraftColumn(isNew: false);
            if (await new ColumnWindow(draft, table).ShowDialog<bool>(owner))
            {
                table.ApplyColumn(draft, isNew: false);
            }
        }
    }
}
