using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.TableDesign;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The menus of a table and of the folders of the explorer.</summary>
public partial class ConnectionTreeView
{
    private static MetadataNodeViewModel? NodeOf(object? sender) => (sender as Control)?.DataContext as MetadataNodeViewModel;

    private async void OnGenerateSqlAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && NodeOf(sender) is { } node && tree.ActivateOwner(node) is { } workspace)
        {
            // The DDL item has no kind: the script of the database itself.
            await workspace.GenerateSqlAsync(node, (sender as MenuItem)?.Tag is SqlTemplateKind kind ? kind : null);
        }
    }

    private async void OnNewDocumentAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && NodeOf(sender) is { } node && tree.ActivateOwner(node) is { } workspace
            && workspace.CreateDocumentIn(node) is { } item && TopLevel.GetTopLevel(this) is Window owner)
        {
            await ItemEditWindow.ShowAsync(owner, item);
        }
    }

    // A folder of tables stands for its database.
    private static (SessionWorkspaceViewModel? Workspace, MetadataNodeViewModel? Node) ContainerTarget(object? line) => line switch
    {
        MetadataNodeViewModel node => (node.Session, node),
        MetadataFolderViewModel folder => (folder.Parent?.Session, folder.Parent),
        SessionNodeViewModel server => (server.Workspace, null),
        _ => (null, null),
    };

    private async void OnContainerActionAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ConnectionTreeViewModel tree || sender is not MenuItem { Tag: ContainerActionKind kind } menu)
        {
            return;
        }

        var (workspace, node) = ContainerTarget(menu.DataContext);
        if (node is not null)
        {
            workspace = tree.ActivateOwner(node);
        }

        if (workspace?.CreateContainerEdit(node, kind) is { } item && TopLevel.GetTopLevel(this) is Window owner)
        {
            await ItemEditWindow.ShowAsync(owner, item);
        }
    }

    private async void OnNewKeyAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && NodeOf(sender) is { } node && tree.ActivateOwner(node) is { } workspace
            && workspace.CreateKeyIn(node) is { } item && TopLevel.GetTopLevel(this) is Window owner)
        {
            await ItemEditWindow.ShowAsync(owner, item);
        }
    }

    private void OnCopyTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("copyTable", node);
        }
    }

    private void OnPasteTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("pasteTable", node);
        }
    }

    private void OnRenameTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("renameTable", node);
        }
    }

    private void OnTruncateTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("truncateTable", node);
        }
    }

    private void OnVacuumTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("vacuumTable", node);
        }
    }

    private async void OnVacuumDatabaseAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && ConnectionOf(sender) is { } node && await tree.EnsureSessionAsync(node) is { } workspace
            && workspace.VacuumDatabaseCommand.CanExecute(null) && TopLevel.GetTopLevel(this) is Window parent)
        {
            workspace.VacuumDatabaseCommand.Execute(null);
            await AdminActionWindow.ShowAsync(parent, workspace);
        }
    }

    private void OnDropTable(object? sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } node)
        {
            RunTableActionAsync("dropTable", node);
        }
    }

    // Schemas and views: the tag of the item says which action.
    private void OnObjectAction(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string id } && NodeOf(sender) is { } node)
        {
            RunTableActionAsync(id, node);
        }
    }

    private void OnEditDefinition(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && NodeOf(sender) is { } node && tree.ActivateOwner(node) is { } workspace)
        {
            workspace.SelectedNode = node;
            workspace.EditDefinitionCommand.Execute(null);
        }
    }

    /// <summary>Copies, pastes, renames or drops a table, from its menu or its keys.</summary>
    public async void RunTableActionAsync(string id, MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (DataContext is not ConnectionTreeViewModel tree)
        {
            return;
        }

        if (id == "copyTable")
        {
            tree.CopiedTable = node;
            return;
        }

        if (id == "pasteTable")
        {
            if (tree.CanPasteOn(node) && TopLevel.GetTopLevel(this) is Window window && await tree.PreparePasteAsync() is { } paste)
            {
                await new PasteTableWindow { DataContext = paste }.ShowDialog(window);
            }

            return;
        }

        tree.SelectedItem = node;
        if (tree.ActivateOwner(node) is not { } workspace)
        {
            return;
        }

        workspace.SelectedNode = node;
        var command = id switch
        {
            "renameTable" => workspace.RenameTableCommand,
            "truncateTable" => workspace.TruncateTableCommand,
            "vacuumTable" => workspace.VacuumTableCommand,
            "createSchema" => workspace.CreateSchemaCommand,
            "dropSchema" => workspace.DropSchemaCommand,
            "dropView" => workspace.DropViewCommand,
            "dropObject" => workspace.DropObjectCommand,
            "refreshView" => workspace.RefreshViewCommand,
            "alterSequence" => workspace.AlterSequenceCommand,
            _ => workspace.DropTableCommand,
        };
        if (command.CanExecute(null) && TopLevel.GetTopLevel(this) is Window parent)
        {
            command.Execute(null);
            await AdminActionWindow.ShowAsync(parent, workspace);
        }
    }

    private void OnFolderEditor(object? sender, RoutedEventArgs e) => OnTablesEditor(sender, e);

    private async void OnFolderCreateAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel objects && Folder(sender) is { CanCreate: true, IsSchemaObjects: true } group)
        {
            await NewSchemaObjectAsync(objects, group);
            return;
        }

        if (DataContext is not ConnectionTreeViewModel tree || Folder(sender) is not { CanCreate: true, Parent: { } parent } folder
            || tree.ActivateOwner(parent) is not { } workspace)
        {
            return;
        }

        if (folder.Kind == FolderKind.Views)
        {
            workspace.OpenInNewTab("CREATE VIEW nome_da_view AS\nSELECT *\nFROM nome_da_tabela;\n");
        }
        else if (folder.Kind == FolderKind.Triggers)
        {
            if (folder.IsOfTable)
            {
                await workspace.GenerateSqlAsync(parent, SqlTemplateKind.Trigger);
            }
            else
            {
                workspace.OpenInNewTab("CREATE TRIGGER nome_do_trigger\nAFTER INSERT ON nome_da_tabela\nBEGIN\n    -- comandos\nEND;\n");
            }
        }
        else if (Shell is { } shell)
        {
            await shell.ShowTableEditorAsync(parent, TabOf(folder.Kind), create: true);
        }
    }

    // A new sequence has a form; a new routine is a model in the editor, which the user completes and runs.
    private async Task NewSchemaObjectAsync(ConnectionTreeViewModel tree, MetadataFolderViewModel folder)
    {
        var workspace = folder.Parent is { } schema ? tree.ActivateOwner(schema) : folder.Session;
        if (workspace is null)
        {
            return;
        }

        if (folder.Kind != FolderKind.Sequences)
        {
            var kind = folder.Kind == FolderKind.Functions ? DatabaseObjectKind.Function : DatabaseObjectKind.Procedure;
            if (tree.RoutineTemplate(workspace.Profile.ConnectorId, kind) is { } template)
            {
                workspace.OpenInNewTab(template);
            }
        }
        else if (TopLevel.GetTopLevel(this) is Window window)
        {
            await workspace.NewSequenceAsync(folder.Parent);
            await AdminActionWindow.ShowAsync(window, workspace);
        }
    }

    // The positions of the tabs of the table screen.
    private static int TabOf(FolderKind kind) => kind switch
    {
        FolderKind.Keys => 1,
        FolderKind.ForeignKeys => 2,
        FolderKind.Indexes => 3,
        FolderKind.Triggers => 5,
        _ => 0,
    };

    private async void OnFolderEditAsync(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { IsOfTable: true, Parent: { } table } folder && Shell is { } shell)
        {
            await shell.ShowTableEditorAsync(table, TabOf(folder.Kind));
        }
    }

    private async void OnEditTableAsync(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: int tab } && NodeOf(sender) is { } node && Shell is { } shell)
        {
            await shell.ShowTableEditorAsync(node, tab);
        }
    }

    private void OnFolderShowAll(object? sender, RoutedEventArgs e) => OnAllTables(sender, e);

    private async void OnFolderFilterAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && Folder(sender) is { } folder && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choices = tree.TableChoices(folder);
            if (await new ConnectionFilterWindow(choices, folder.Name, Strings.FolderFilterHint).ShowDialog<bool>(owner))
            {
                tree.ShowTables(folder, choices);
            }
        }
    }

    private void OnFolderOpenData(object? sender, RoutedEventArgs e)
    {
        if (Folder(sender) is { IsOfTable: true, Parent: { } table })
        {
            Show(table);
        }
    }
}
