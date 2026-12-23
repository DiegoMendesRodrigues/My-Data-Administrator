using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The menu of a group and the dragging of a connection from one group to another.</summary>
public partial class ConnectionTreeView
{
    // Less than this is a click that shook, not a drag.
    private const double DragDistance = 6;

    private ConnectionNodeViewModel? _pressed;
    private Point _pressedAt;
    private bool _dragging;
    private ConnectionFolderViewModel? _target;

    private void WatchDragging()
    {
        var tree = this.FindControl<TreeView>("ObjectTree")!;
        tree.AddHandler(PointerPressedEvent, OnDragPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        tree.AddHandler(PointerMovedEvent, OnDragMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        tree.AddHandler(PointerReleasedEvent, OnDragReleasedAsync, RoutingStrategies.Tunnel, handledEventsToo: true);
        tree.PointerCaptureLost += (_, _) => EndDrag();
    }

    private void OnDragPressed(object? sender, PointerPressedEventArgs e)
    {
        EndDrag();
        if (sender is TreeView tree && e.GetCurrentPoint(tree).Properties.IsLeftButtonPressed
            && (e.Source as Control)?.DataContext is ConnectionNodeViewModel node)
        {
            _pressed = node;
            _pressedAt = e.GetPosition(tree);
        }
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is null || sender is not TreeView tree)
        {
            return;
        }

        var at = e.GetPosition(tree);
        if (!_dragging)
        {
            var moved = at - _pressedAt;
            if (Math.Abs(moved.X) < DragDistance && Math.Abs(moved.Y) < DragDistance)
            {
                return;
            }

            _dragging = true;
            tree.Cursor = new Cursor(StandardCursorType.DragMove);
        }

        Target(GroupAt(tree, at));
    }

    private async void OnDragReleasedAsync(object? sender, PointerReleasedEventArgs e)
    {
        var node = _pressed;
        var target = _dragging && sender is TreeView tree ? GroupAt(tree, e.GetPosition(tree)) : null;
        EndDrag();
        if (node is not null && target is not null && DataContext is ConnectionTreeViewModel model)
        {
            await model.MoveAsync(node, target);
        }
    }

    // The group of the line under the pointer: its own line or anything inside it.
    private static ConnectionFolderViewModel? GroupAt(TreeView tree, Point at) =>
        (tree.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors().OfType<TreeViewItem>()
            .Select(i => i.DataContext).OfType<ConnectionFolderViewModel>().FirstOrDefault();

    private void Target(ConnectionFolderViewModel? folder)
    {
        if (ReferenceEquals(folder, _target))
        {
            return;
        }

        if (_target is not null)
        {
            _target.IsDropTarget = false;
        }

        _target = folder;
        if (folder is not null)
        {
            folder.IsDropTarget = true;
        }
    }

    private void EndDrag()
    {
        Target(null);
        _pressed = null;
        _dragging = false;
        if (this.FindControl<TreeView>("ObjectTree") is { } tree)
        {
            tree.Cursor = Cursor.Default;
        }
    }

    private static ConnectionFolderViewModel? Group(object? sender) => (sender as Control)?.DataContext as ConnectionFolderViewModel;

    private async void OnCreateGroupAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && TopLevel.GetTopLevel(this) is Window owner
            && await new TextPromptWindow(Strings.GroupCreate, Strings.GroupName, string.Empty, n => tree.GroupNameProblem(n)).ShowDialog<string?>(owner) is { } name)
        {
            await tree.CreateGroupAsync(name);
        }
    }

    private async void OnRenameGroupAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && Group(sender) is { } folder && TopLevel.GetTopLevel(this) is Window owner
            && await new TextPromptWindow(Strings.GroupRename, Strings.GroupName, folder.Name, n => tree.GroupNameProblem(n, folder.Name)).ShowDialog<string?>(owner) is { } name
            && name != folder.Name)
        {
            await tree.RenameGroupAsync(folder.Name, name);
        }
    }

    private async void OnFilterGroupAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choices = tree.GroupChoices();
            if (await new ConnectionFilterWindow(choices, Strings.GroupFilterTitle, Strings.GroupFilterHint).ShowDialog<bool>(owner))
            {
                await tree.ShowGroupsAsync(choices);
            }
        }
    }

    private async void OnClearGroupFilterAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree)
        {
            await tree.ClearGroupFilterAsync();
        }
    }

    private async void OnManageGroupsAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && TopLevel.GetTopLevel(this) is Window owner)
        {
            await new GroupManagerWindow(tree).ShowDialog(owner);
        }
    }

    // The same actions on the empty part of the panel: with every group hidden there is no group to right-click.
    private void OnPanelMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var tree = this.FindControl<TreeView>("ObjectTree")!;
        if (tree.GetVisualDescendants().OfType<TreeViewItem>().Any(i => i.IsPointerOver))
        {
            e.Cancel = true;
            return;
        }

        if (sender is ContextMenu menu && DataContext is ConnectionTreeViewModel model)
        {
            foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "PanelClearGroups"))
            {
                item.IsEnabled = model.HasHiddenGroups;
            }
        }
    }

    private void OnGroupMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (sender is ContextMenu menu && DataContext is ConnectionTreeViewModel model)
        {
            foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "ClearGroups"))
            {
                item.IsEnabled = model.HasHiddenGroups;
            }
        }
    }

    private async void OnDeleteGroupAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectionTreeViewModel tree && Group(sender) is { } folder)
        {
            await tree.DeleteGroupAsync(folder.Name);
        }
    }
}
