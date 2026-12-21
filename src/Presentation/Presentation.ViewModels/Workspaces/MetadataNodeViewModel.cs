using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A node of the object explorer; children load when it is first expanded.</summary>
public sealed partial class MetadataNodeViewModel : ViewModelBase
{
    private static readonly DatabaseObject PlaceholderObject =
        new(string.Empty, string.Empty, DatabaseObjectKind.Unknown, null, null, null, null, null, null, new Dictionary<string, string?>());

    private readonly SessionWorkspaceViewModel? _owner;
    private bool _loaded;

    internal MetadataNodeViewModel(SessionWorkspaceViewModel owner, DatabaseObject databaseObject)
    {
        _owner = owner;
        Object = databaseObject;
        if (HasChildren(databaseObject.Kind))
        {
            Children.Add(new MetadataNodeViewModel());
        }
    }

    private MetadataNodeViewModel()
    {
        Object = PlaceholderObject;
        IsPlaceholder = true;
        _loaded = true;
    }

    /// <summary>The database object.</summary>
    public DatabaseObject Object { get; }

    /// <summary>Whether this is the "loading" placeholder.</summary>
    public bool IsPlaceholder { get; }

    /// <summary>Text shown in the tree.</summary>
    public string Name => IsPlaceholder ? Strings.WorkspaceLoading : Object.Name;

    /// <summary>Type and key information of columns; kind of other objects.</summary>
    public string Detail => IsPlaceholder
        ? string.Empty
        : Object.Kind == DatabaseObjectKind.Column
            ? string.Join(' ', new[] { Object.DataType, Object.IsPrimaryKey == true ? "PK" : null, Object.IsNullable == false ? "NOT NULL" : null }
                .Where(s => !string.IsNullOrEmpty(s)))
            : Object.Kind.ToString().ToUpperInvariant();

    /// <summary>Child nodes.</summary>
    public ObservableCollection<MetadataNodeViewModel> Children { get; } = [];

    /// <summary>Whether the node passes the explorer filter.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    /// <summary>Whether the node is expanded in the tree.</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>Task of the last child load, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Loads the children now, without expanding the node (completion needs the columns of a table).</summary>
    internal Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            Loading = LoadAsync();
        }

        return Loading;
    }

    /// <summary>Loads the children again (after an administrative action changed them).</summary>
    internal Task ReloadChildrenAsync()
    {
        _loaded = true;
        Loading = LoadAsync();
        return Loading;
    }

    partial void OnIsExpandedChanged(bool value)
    {
        if (value && !_loaded)
        {
            _loaded = true;
            Loading = LoadAsync();
        }
    }

    /// <summary>
    /// Shows the node when its name, an ancestor's name or a loaded descendant matches
    /// <paramref name="filter"/>; expands loaded nodes with matching descendants. Returns whether
    /// the node is visible.
    /// </summary>
    internal bool ApplyFilter(string filter, bool ancestorMatches = false)
    {
        var matches = filter.Length == 0 || ancestorMatches
            || (!IsPlaceholder && Object.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        var childMatches = false;
        foreach (var child in Children)
        {
            childMatches |= child.ApplyFilter(filter, matches) && !child.IsPlaceholder;
        }

        if (filter.Length > 0 && !matches && childMatches && _loaded)
        {
            IsExpanded = true;
        }

        IsVisible = matches || childMatches;
        return IsVisible;
    }

    private static bool HasChildren(DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema
            or DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

    private async Task LoadAsync()
    {
        var children = await _owner!.LoadChildrenAsync(this);
        Children.Clear();
        foreach (var child in children)
        {
            Children.Add(child);
        }

        _owner.ReapplyFilter();
    }
}
