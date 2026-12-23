using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The groups of the panel with how many connections each has; creates, renames and deletes them.</summary>
public sealed class GroupManagerWindow : Window
{
    private readonly ConnectionTreeViewModel _tree;
    private readonly ListBox _list = new() { Name = "GroupList" };
    private readonly Button _rename = Command(Strings.GroupRename, "GroupManagerRename");
    private readonly Button _delete = Command(Strings.GroupDelete, "GroupManagerDelete");
    private IReadOnlyList<(string Name, int Connections)> _groups = [];

    /// <summary>Creates the window.</summary>
    public GroupManagerWindow(ConnectionTreeViewModel tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        _tree = tree;
        Title = Strings.GroupManage;
        Width = 540;
        Height = 420;
        ShowInTaskbar = false;

        var create = Command(Strings.GroupCreate, "GroupManagerCreate");
        var close = Command(Strings.GroupManageClose, "GroupManagerClose");
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        create.Click += async (_, _) => await CreateAsync();
        _rename.Click += async (_, _) => await RenameAsync();
        _delete.Click += async (_, _) => await DeleteAsync();
        _list.SelectionChanged += (_, _) => Enable();

        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var button in new[] { create, _rename, _delete, close })
        {
            button.Margin = new Thickness(0, 0, 8, 4);
            actions.Children.Add(button);
        }

        var panel = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        panel.Children.Add(_list);
        Content = panel;
        Reload(null);
    }

    private static Button Command(string text, string name) =>
        new() { Name = name, Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };

    private string? Selected => _list.SelectedIndex >= 0 && _list.SelectedIndex < _groups.Count ? _groups[_list.SelectedIndex].Name : null;

    private void Reload(string? select)
    {
        _groups = _tree.GroupSummaries();
        _list.ItemsSource = _groups.Select(g => Strings.Format(Strings.GroupManageLine, g.Name, g.Connections)).ToArray();
        _list.SelectedIndex = _groups.ToList().FindIndex(g => g.Name == select);
        Enable();
    }

    private void Enable()
    {
        _rename.IsEnabled = Selected is not null;
        _delete.IsEnabled = _list.SelectedIndex >= 0 && _list.SelectedIndex < _groups.Count && _groups[_list.SelectedIndex].Connections == 0;
    }

    private async Task CreateAsync()
    {
        if (await new TextPromptWindow(Strings.GroupCreate, Strings.GroupName, string.Empty, n => _tree.GroupNameProblem(n)).ShowDialog<string?>(this) is { } name)
        {
            await _tree.CreateGroupAsync(name);
            Reload(name);
        }
    }

    private async Task RenameAsync()
    {
        if (Selected is { } group
            && await new TextPromptWindow(Strings.GroupRename, Strings.GroupName, group, n => _tree.GroupNameProblem(n, group)).ShowDialog<string?>(this) is { } name
            && name != group)
        {
            await _tree.RenameGroupAsync(group, name);
            Reload(name);
        }
    }

    private async Task DeleteAsync()
    {
        if (Selected is { } group)
        {
            await _tree.DeleteGroupAsync(group);
            Reload(null);
        }
    }
}
