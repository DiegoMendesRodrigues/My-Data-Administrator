using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The "Conexões" panel.</summary>
public partial class ConnectionTreeView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ConnectionTreeView()
    {
        InitializeComponent();
        WatchDragging();
        DataContextChanged += async (_, _) =>
        {
            if (DataContext is ConnectionTreeViewModel tree)
            {
                await tree.LoadHiddenAsync();
            }
        };
    }

    // The keys shown are the ones in use, which the user may have changed.
    private void OnConnectionMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || Shell is not { } shell)
        {
            return;
        }

        // The menu gets the data of its line only when it opens: what depends on it is set right after.
        EnableItems(menu, shell);
        Dispatcher.UIThread.Post(() => EnableItems(menu, shell));
    }

    private void EnableItems(ContextMenu menu, ShellViewModel shell)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Name == "ClearConnectionFilter")
            {
                item.IsEnabled = (DataContext as ConnectionTreeViewModel)?.HasHidden == true;
            }

            if (item.Name is "ImportConnectionItem" or "CompareConnectionItem" or "CompareDataItem" or "ImportFolderItem" or "ModelFolderItem" or "ImportTableItem" or "ModelTableItem" or "GenerateTableItem")
            {
                // Only relational databases have a structure to model, compare and import into; importing also writes.
                var profile = ProfileOf(menu.DataContext);
                item.IsEnabled = profile is { } p && (DataContext as ConnectionTreeViewModel)?.IsRelational(p.ConnectorId) == true
                    && !(p.ReadOnly && (item.Name.StartsWith("Import", StringComparison.Ordinal) || item.Name == "GenerateTableItem"));
                if (item.Name == "GenerateTableItem")
                {
                    ToolTip.SetTip(item, profile is { ReadOnly: true } ? Strings.GenerateReadOnly : null);
                }
            }

            if (item.Name == "DebugItem")
            {
                item.IsVisible = menu.DataContext is MetadataNodeViewModel { Object.Kind: DatabaseObjectKind.Function or DatabaseObjectKind.Procedure, Session: { } session }
                    && (DataContext as ConnectionTreeViewModel)?.CanDebug(session.Profile.ConnectorId) == true;
            }

            if (item.Name == "AddFavoriteItem")
            {
                item.IsVisible = menu.DataContext is MetadataNodeViewModel candidate && IsData(candidate);
            }

            if (item.Name is "NewCollectionItem" or "DropCollectionItem")
            {
                // Creating or dropping a collection (ADR-MDA-084): a database or its folder of tables, and a collection.
                var profile = ProfileOf(menu.DataContext);
                var node = menu.DataContext as MetadataNodeViewModel ?? (menu.DataContext as MetadataFolderViewModel)?.Parent;
                var kind = node?.Object.Kind;
                item.IsVisible = profile is { ReadOnly: false, ConnectorId: "mongodb" } && (item.Name == "NewCollectionItem"
                    ? kind == DatabaseObjectKind.Catalog && menu.DataContext is not MetadataFolderViewModel { IsTablesFolder: false }
                    : kind is DatabaseObjectKind.Table or DatabaseObjectKind.Collection);
            }

            if (item.Name is "NewDocumentItem" or "NewKeyItem")
            {
                // Only the connectors tested for writes, and never on a read-only profile (ADR-MDA-080, ADR-MDA-081).
                var profile = ProfileOf(menu.DataContext);
                var kind = (menu.DataContext as MetadataNodeViewModel)?.Object.Kind;
                item.IsVisible = profile is { ReadOnly: false } && (item.Name == "NewDocumentItem"
                    ? profile.ConnectorId == "mongodb" && kind is DatabaseObjectKind.Table or DatabaseObjectKind.Collection
                    : profile.ConnectorId == "redis" && kind is DatabaseObjectKind.Catalog or DatabaseObjectKind.Table);
            }

            if (item.Name is "VacuumTableItem" or "VacuumDatabaseItem")
            {
                var profile = ProfileOf(menu.DataContext);
                var tree = DataContext as ConnectionTreeViewModel;
                item.IsEnabled = profile is { ReadOnly: false } p && tree is not null
                    && (item.Name == "VacuumTableItem" ? tree.CanVacuumTable(p.ConnectorId) : tree.CanVacuumDatabase(p.ConnectorId));
            }

            if (item.Name is "DropObjectItem" or "RefreshViewItem" or "EditDefinitionItem" or "AlterSequenceItem")
            {
                var node = menu.DataContext as MetadataNodeViewModel;
                var tree = DataContext as ConnectionTreeViewModel;
                var profile = ProfileOf(menu.DataContext);
                item.IsVisible = node is { IsPlaceholder: false } && tree is not null && profile is not null && item.Name switch
                {
                    "DropObjectItem" => !profile.ReadOnly && tree.CanDropObject(profile.ConnectorId, node.Object.Kind),
                    "RefreshViewItem" => !profile.ReadOnly && node.Object.Kind == DatabaseObjectKind.MaterializedView && tree.CanRefreshView(profile.ConnectorId),
                    "AlterSequenceItem" => !profile.ReadOnly && node.Object.Kind == DatabaseObjectKind.Sequence && tree.CanAlterSequence(profile.ConnectorId),
                    _ => tree.CanEditDefinition(profile.ConnectorId, node.Object.Kind),
                };
            }

            if (item.Name is "CreateSchemaItem" or "DropSchemaItem")
            {
                item.IsEnabled = ProfileOf(menu.DataContext) is { ReadOnly: false } schemaOwner
                    && (DataContext as ConnectionTreeViewModel)?.CanChangeSchemas(schemaOwner.ConnectorId) == true;
            }

            if (item.Name == "PasteTableItem")
            {
                item.IsEnabled = menu.DataContext is MetadataNodeViewModel node && (DataContext as ConnectionTreeViewModel)?.CanPasteOn(node) == true;
            }

            if (item.Tag is string id)
            {
                item.InputGesture = ShortcutGestures.ToKeyGesture.Convert(shell.Shortcuts.Keys[id], typeof(KeyGesture), null, CultureInfo.InvariantCulture) as KeyGesture;
            }
        }
    }

    private static MetadataFolderViewModel? Folder(object? sender) => (sender as Control)?.DataContext as MetadataFolderViewModel;

    private void OnTablesEditor(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { } folder)
        {
            (DataContext as ConnectionTreeViewModel)?.OpenEditorOf(folder);
        }
    }

    private void OnSchemasEditor(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SchemasFolderViewModel folder)
        {
            (DataContext as ConnectionTreeViewModel)?.OpenEditorOf(folder);
        }
    }

    private async void OnRefreshSchemasAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SchemasFolderViewModel folder)
        {
            await folder.RefreshAsync();
        }
    }

    private void OnNewTable(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { } folder && Shell is { } shell)
        {
            shell.Explorer.SelectedItem = folder;
            shell.NewTableCommand.Execute(null);
        }
    }

    private void OnAllTables(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { } folder)
        {
            (DataContext as ConnectionTreeViewModel)?.ShowAllTables(folder);
        }
    }

    private async void OnFilterTablesAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && Folder(sender) is { } folder && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choices = tree.TableChoices(folder);
            if (await new ConnectionFilterWindow(choices, Strings.TableFilterTitle, Strings.TableFilterHint).ShowDialog<bool>(owner))
            {
                tree.ShowTables(folder, choices);
            }
        }
    }

    private void OnClearTableFilter(object? sender, RoutedEventArgs e) => OnAllTables(sender, e);

    private async void OnClearConnectionFilterAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree)
        {
            await tree.ClearFilterAsync();
        }
    }

    private async void OnRefreshTablesAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && Folder(sender) is { } folder)
        {
            await tree.RefreshTablesAsync(folder);
        }
    }

    private async void OnRefreshConnectionAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SessionNodeViewModel { Workspace: { } workspace })
        {
            await workspace.RefreshObjectsAsync();
        }
    }

    private void OnNewConnection(object? sender, RoutedEventArgs e) => Shell?.NewConnectionCommand.Execute(null);

    private async void OnConnectAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && (sender as Control)?.DataContext is ConnectionNodeViewModel node)
        {
            await tree.ConnectAsync(node);
        }
    }

    private async void OnFilterAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choices = tree.Choices();
            if (await new ConnectionFilterWindow(choices).ShowDialog<bool>(owner))
            {
                await tree.ShowAsync(choices);
            }
        }
    }

    private ShellViewModel? Shell => TopLevel.GetTopLevel(this)?.DataContext as ShellViewModel;

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        switch ((e.Source as Control)?.DataContext)
        {
            case SessionNodeViewModel { IsConnected: true } connection:
                (DataContext as ConnectionTreeViewModel)?.OpenEditorCommand.Execute(connection);
                break;
            case PrincipalNodeViewModel principal:
                _ = Shell?.ShowPrincipalAsync(principal);
                break;
            case MetadataNodeViewModel node when IsData(node):
                Show(node);
                break;
            case CatalogItemViewModel item:
                _ = ShowCatalogAsync(item.Folder, item);
                break;
            case CatalogLinkViewModel link:
                _ = ShowLinkAsync(link);
                break;
        }
    }

    private async Task ShowCatalogAsync(CatalogFolderViewModel folder, CatalogItemViewModel? item)
    {
        if (DataContext is ConnectionTreeViewModel tree && TopLevel.GetTopLevel(this) is Window owner)
        {
            await CatalogWindow.ShowAsync(owner, tree.Dialog(folder, item));
        }
    }

    private async Task ShowLinkAsync(CatalogLinkViewModel link)
    {
        if (DataContext is not ConnectionTreeViewModel tree || Shell is not { } shell || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (link.Target == CatalogLinkTarget.Tasks)
        {
            await SavedTasksWindow.ShowAsync(owner, tree.Tasks(link.Workspace), shell);
        }
        else
        {
            await shell.ShowSessionsAsync(link.Workspace);
        }
    }

    private void OnCatalogNew(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CatalogFolderViewModel folder)
        {
            _ = ShowCatalogAsync(folder, null);
        }
    }

    private void OnCatalogRefresh(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CatalogFolderViewModel folder)
        {
            _ = folder.ReloadAsync();
        }
    }

    private async void OnOpenDatabaseAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is DatabaseNodeViewModel node)
        {
            node.IsExpanded = true;
            await node.Loading;
        }
    }

    private void OnDatabaseProperties(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is DatabaseNodeViewModel node)
        {
            _ = ShowCatalogAsync(node.Folder, node.Properties);
        }
    }

    private void OnCatalogProperties(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CatalogItemViewModel item)
        {
            _ = ShowCatalogAsync(item.Folder, item);
        }
    }

    private async void OnNewPrincipalAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PrincipalFolderViewModel folder && Shell is { } shell)
        {
            await shell.ShowNewPrincipalAsync(folder);
        }
    }

    private async void OnRefreshPrincipalsAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is PrincipalFolderViewModel folder)
        {
            await folder.Security.RefreshAsync();
        }
    }

    private async void OnOpenEditorAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && (sender as Control)?.DataContext is SessionNodeViewModel node)
        {
            await tree.OpenEditorCommand.ExecuteAsync(node);
        }
    }

    private void OnDisconnect(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SessionNodeViewModel { Workspace: { } workspace })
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

    private async void OnAddFavoriteAsync(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MetadataNodeViewModel node && Shell?.Project is { } project)
        {
            await project.AddFavoriteAsync(node);
        }
    }

    private void OnOpenData(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MetadataNodeViewModel node)
        {
            Show(node);
        }
    }

    private static bool IsData(MetadataNodeViewModel node) =>
        node.Object.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView or DatabaseObjectKind.Collection;

    private void Show(MetadataNodeViewModel node)
    {
        if (DataContext is not ConnectionTreeViewModel tree)
        {
            return;
        }

        tree.SelectedItem = node;
        if (tree.ActivateOwner(node) is { } workspace && workspace.OpenDataCommand.CanExecute(null))
        {
            workspace.OpenDataCommand.Execute(null);
        }
    }
}
