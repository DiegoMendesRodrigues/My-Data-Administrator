using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A line of the explorer tree.</summary>
public abstract partial class ExplorerItemViewModel : ViewModelBase
{
    /// <summary>Whether the line is expanded.</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>Whether the line passes the filter.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    partial void OnIsExpandedChanged(bool value) => OnExpandedChanged(value);

    /// <summary>Called when the line expands or collapses.</summary>
    private protected virtual void OnExpandedChanged(bool expanded)
    {
    }
}

/// <summary>What a folder of the explorer holds.</summary>
public enum FolderKind
{
    /// <summary>Anything else.</summary>
    Other,

    /// <summary>Columns of a table.</summary>
    Columns,

    /// <summary>Foreign keys of a table.</summary>
    ForeignKeys,

    /// <summary>Keys of a table.</summary>
    Keys,

    /// <summary>Indexes.</summary>
    Indexes,

    /// <summary>Triggers.</summary>
    Triggers,

    /// <summary>Views.</summary>
    Views,
}

/// <summary>A folder of the explorer: objects of one kind.</summary>
public partial class MetadataFolderViewModel : ExplorerItemViewModel
{
    /// <summary>"3 of 5" while a filter hides part of the folder; <c>null</c> when everything shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    private string? _filterNote;

    internal MetadataFolderViewModel(string name, IReadOnlyList<ViewModelBase> items)
    {
        Name = name;
        Items = items;
    }

    /// <summary>Folder name.</summary>
    public string Name { get; }

    /// <summary>The object the folder belongs to: a table or a schema.</summary>
    public MetadataNodeViewModel? Parent { get; internal init; }

    /// <summary>What it holds.</summary>
    public FolderKind Kind { get; internal init; }

    /// <summary>The session of the folder; a folder at the root has no parent object.</summary>
    public SessionWorkspaceViewModel? Session { get; internal init; }

    /// <summary>The workspace of the folder.</summary>
    internal SessionWorkspaceViewModel? Owner => Session ?? Parent?.Owner;

    /// <summary>Explains an empty folder; <c>null</c> when it has objects.</summary>
    public virtual string? EmptyTip => Items.Count == 0 ? Strings.FolderEmptyTip : null;

    /// <summary>Text of "create" in the menu of the folder.</summary>
    public string CreateText => Kind switch
    {
        FolderKind.Columns => Strings.FolderNewColumn,
        FolderKind.ForeignKeys => Strings.FolderNewForeignKey,
        FolderKind.Keys => Strings.FolderNewKey,
        FolderKind.Indexes => Strings.FolderNewIndex,
        FolderKind.Triggers => Strings.FolderNewTrigger,
        FolderKind.Views => Strings.FolderNewView,
        _ => Strings.FolderNewItem,
    };

    /// <summary>Text of "edit" in the menu of a folder of a table.</summary>
    public string EditText => Strings.Format(Strings.FolderEdit, Name);

    /// <summary>Text of "show all" in the menu of the folder.</summary>
    public string ShowAllText => Strings.Format(Strings.FolderShowAll, Name);

    /// <summary>Whether something can be created here: a part of a table, or the model of a view or trigger.</summary>
    public bool CanCreate => Kind != FolderKind.Other && Parent?.Owner is { IsReadOnly: false }
        && (IsOfTable || Kind is FolderKind.Views or FolderKind.Triggers);

    /// <summary>Whether the folder is of one table, whose data can be opened.</summary>
    public bool IsOfTable => Parent?.Object.Kind == Domain.Databases.DatabaseObjectKind.Table;

    /// <summary>The schema node, when this is its folder of tables; it has the menu of tables.</summary>
    public MetadataNodeViewModel? TablesOf { get; internal init; }

    /// <summary>What it holds.</summary>
    public IReadOnlyList<ViewModelBase> Items { get; }

    /// <summary>Whether a filter hides part of the folder.</summary>
    public bool IsFiltered => FilterNote is not null;

    internal virtual void ApplyVisibility(bool expandMatches)
    {
        var shown = Items.Count(i => i is not MetadataNodeViewModel node || node.IsVisible);
        FilterNote = shown < Items.Count ? Strings.Format(Strings.FilteredCount, shown, Items.Count) : null;

        // A folder of tables hidden by its own filter stays, so the filter can be seen and undone.
        var keep = Owner is { } owner && Items.OfType<MetadataNodeViewModel>().Any(n => owner.HiddenTables.Contains(n.Object.Id));

        // An empty folder is noise among the matches of a filter.
        IsVisible = Items.Count == 0 ? !expandMatches : shown > 0 || keep;
        if (expandMatches && IsVisible)
        {
            IsExpanded = true;
        }
    }
}

/// <summary>The folder of tables of a schema: the one with a menu.</summary>
public sealed class TablesFolderViewModel : MetadataFolderViewModel
{
    internal TablesFolderViewModel(string name, IReadOnlyList<ViewModelBase> items, MetadataNodeViewModel schema)
        : base(name, items) => TablesOf = schema;
}

/// <summary>
/// The "Índices" folder of a schema, or of a database without schemas: the indexes of all its tables, read only when it is
/// opened (ADR-MDA-070).
/// </summary>
public sealed class IndexesFolderViewModel : MetadataFolderViewModel
{
    private readonly ObservableCollection<ViewModelBase> _items;
    private readonly SessionWorkspaceViewModel _session;
    private bool _requested;
    private bool _loaded;
    private int _version;

    internal IndexesFolderViewModel(SessionWorkspaceViewModel session, MetadataNodeViewModel? container)
        : this(session, container, [Waiting()])
    {
    }

    private IndexesFolderViewModel(SessionWorkspaceViewModel session, MetadataNodeViewModel? container, ObservableCollection<ViewModelBase> items)
        : base(Strings.FolderIndexes, items)
    {
        _items = items;
        _session = session;
        Session = session;
        Parent = container;
        Kind = FolderKind.Indexes;
    }

    /// <summary>Task of the last read, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Empty only after it was read.</summary>
    public override string? EmptyTip => _loaded && _items.Count == 0 ? Strings.FolderEmptyTip : null;

    /// <summary>Whether the last read failed.</summary>
    internal bool Failed { get; private set; }

    /// <summary>The indexes read.</summary>
    internal IEnumerable<MetadataNodeViewModel> Indexes => _items.OfType<MetadataNodeViewModel>();

    /// <summary>Reads the indexes again.</summary>
    public Task ReloadAsync()
    {
        _requested = true;
        return Loading = LoadAsync();
    }

    /// <summary>The indexes may have changed: an open folder reads them again, a closed one forgets them.</summary>
    internal Task InvalidateAsync()
    {
        if (IsExpanded)
        {
            return ReloadAsync();
        }

        _version++;
        _requested = false;
        _loaded = false;
        Failed = false;
        _items.Clear();
        _items.Add(Waiting());
        FilterNote = null;
        OnPropertyChanged(nameof(EmptyTip));
        return Task.CompletedTask;
    }

    private protected override void OnExpandedChanged(bool expanded)
    {
        if (expanded && !_requested)
        {
            _ = ReloadAsync();
        }
    }

    // A folder not read yet has nothing to match: it stays only when it is not being searched. A failed one always stays.
    internal override void ApplyVisibility(bool expandMatches)
    {
        if (!_loaded)
        {
            FilterNote = null;
            IsVisible = Failed || !expandMatches;
            return;
        }

        base.ApplyVisibility(expandMatches);
    }

    private static ExplorerLeafViewModel Waiting() => new(Strings.WorkspaceLoading, "Index");

    private async Task LoadAsync()
    {
        var version = ++_version;
        var read = await _session.LoadObjectsAsync(Parent?.Object.Id, Domain.Databases.DatabaseObjectKind.Index);

        // A newer read, or an invalidation, replaced this one.
        if (version != _version)
        {
            return;
        }

        _items.Clear();
        Failed = read.Error is not null;
        if (read.Error is { } error)
        {
            // Never shown as an empty folder; opening it again reads again.
            _items.Add(new ExplorerLeafViewModel(error, "Close"));
            _requested = false;
            _loaded = false;
        }
        else
        {
            foreach (var index in read.Nodes)
            {
                index.ShowTable = true;
                _items.Add(index);
            }

            if (read.Truncated)
            {
                _items.Add(new ExplorerLeafViewModel(Strings.Format(Strings.ExplorerTruncated, SessionWorkspaceViewModel.MetadataLimit), "Filter"));
            }

            _loaded = true;
        }

        OnPropertyChanged(nameof(EmptyTip));
        _session.ReapplyFilter();
    }
}

/// <summary>The "Esquemas" folder of a database (ADR-MDA-070). It is only how the tree shows them: ids do not change.</summary>
public sealed class SchemasFolderViewModel : ExplorerItemViewModel
{
    internal SchemasFolderViewModel(SessionWorkspaceViewModel session, MetadataNodeViewModel? parent)
    {
        Session = session;
        Parent = parent;
        IsExpanded = true;
    }

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Folder name.</summary>
    public string Name => Strings.FolderSchemas;
#pragma warning restore CA1822

    /// <summary>The session of the schemas.</summary>
    public SessionWorkspaceViewModel Session { get; }

    /// <summary>The database of the schemas, or <c>null</c> when they are the root.</summary>
    public MetadataNodeViewModel? Parent { get; }

    /// <summary>The schemas.</summary>
    public ObservableCollection<MetadataNodeViewModel> Items { get; } = [];

    /// <summary>Reads the schemas again.</summary>
    public Task RefreshAsync() => Parent?.ReloadChildrenAsync() ?? Session.RefreshObjectsAsync();

    internal void Show(IEnumerable<MetadataNodeViewModel> schemas)
    {
        var wanted = schemas.ToList();
        if (!Items.SequenceEqual(wanted))
        {
            Items.Clear();
            foreach (var schema in wanted)
            {
                Items.Add(schema);
            }
        }
    }

    internal void ApplyVisibility(bool expandMatches)
    {
        IsVisible = Items.Count == 0 ? !expandMatches : Items.Any(i => i.IsVisible);
        if (expandMatches && IsVisible && Items.Count > 0)
        {
            IsExpanded = true;
        }
    }
}

/// <summary>A line of the explorer that is not an object of its own.</summary>
/// <param name="name">Text.</param>
/// <param name="icon">Icon name.</param>
public sealed class ExplorerLeafViewModel(string name, string icon) : ExplorerItemViewModel
{
    /// <summary>Text.</summary>
    public string Name { get; } = name;

    /// <summary>Icon name.</summary>
    public string Icon { get; } = icon;
}
