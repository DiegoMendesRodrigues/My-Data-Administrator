using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>A schema, database or object of the privilege tree, with its box (ADR-MDA-069).</summary>
public sealed partial class PrivilegeNodeViewModel : ObservableObject
{
    private readonly PrincipalViewModel? _owner;
    private bool _refreshing;

    internal PrivilegeNodeViewModel(PrincipalViewModel? owner, string name, string? schema = null, string? metadataId = null)
    {
        _owner = owner;
        Name = name;
        Schema = schema;
        MetadataId = metadataId;
    }

    /// <summary>Name of the schema, database or object.</summary>
    public string Name { get; }

    /// <summary>Schema of an object; <c>null</c> for a schema or database.</summary>
    public string? Schema { get; }

    /// <summary>Set on a line that only groups objects: a schema whose box marks every object of it.</summary>
    internal string? MetadataId { get; }

    internal bool IsGroup => MetadataId is not null;

    /// <summary>Whether the line has a box; the "loading" line does not.</summary>
    public bool HasBox => _owner is not null;

    /// <summary>The objects of a group, read when it is first expanded.</summary>
    public ObservableCollection<PrivilegeNodeViewModel> Children { get; } = [];

    internal bool IsLoaded { get; set; }

    /// <summary>Task of the last read or change, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>Whether the privilege is granted directly once the pending changes are applied; <c>null</c> when mixed.</summary>
    [ObservableProperty]
    private bool? _isChecked = false;

    /// <summary>Through whom the principal also has the privilege, which cannot be changed here.</summary>
    [ObservableProperty]
    private string _note = string.Empty;

    partial void OnIsExpandedChanged(bool value)
    {
        if (value && IsGroup && !IsLoaded && _owner is not null)
        {
            Loading = _owner.LoadObjectsAsync(this);
        }
    }

    partial void OnIsCheckedChanged(bool? value)
    {
        if (!_refreshing && _owner is not null)
        {
            Loading = _owner.MarkAsync(this, value == true);
        }
    }

    // What the server and the pending changes say; it queues nothing.
    internal void Show(bool? isChecked, string note = "")
    {
        _refreshing = true;
        IsChecked = isChecked;
        Note = note;
        _refreshing = false;
    }
}
