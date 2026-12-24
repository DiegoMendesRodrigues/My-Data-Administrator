using System.Collections.ObjectModel;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A node of the object explorer; children load when it is first expanded.</summary>
public sealed class MetadataNodeViewModel : ExplorerItemViewModel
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
            DisplayChildren.Add(Children[0]);
        }
    }

    private MetadataNodeViewModel()
    {
        Object = PlaceholderObject;
        IsPlaceholder = true;
        _loaded = true;
    }

    /// <summary>Whether it is a table, which has a menu of its own.</summary>
    public bool IsTable => Object.Kind == DatabaseObjectKind.Table;

    /// <summary>The session that loaded the object.</summary>
    public SessionWorkspaceViewModel? Session => Owner;

    /// <summary>Whether the object is a column of a table.</summary>
    public bool IsColumn => Object.Kind == DatabaseObjectKind.Column;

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

    /// <summary>What the tree shows under the node: the children grouped in folders.</summary>
    public ObservableCollection<ViewModelBase> DisplayChildren { get; } = [];

    /// <summary>The workspace that loaded the node.</summary>
    internal SessionWorkspaceViewModel? Owner => _owner;

    /// <summary>Name of the icon (<c>Assets/Icons.axaml</c>, without the <c>Icon</c> prefix).</summary>
    public string Icon => Object.Kind switch
    {
        DatabaseObjectKind.Table or DatabaseObjectKind.Collection => "Table",
        DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView => "View",
        DatabaseObjectKind.Column => ColumnIcon(Object.DataType),
        DatabaseObjectKind.Constraint => IsForeignKey(Object) ? "Link" : "Key",
        DatabaseObjectKind.Index => "Index",
        DatabaseObjectKind.Trigger => "Bolt",
        DatabaseObjectKind.Sequence => "Number",
        DatabaseObjectKind.Procedure or DatabaseObjectKind.Function => "Script",
        _ => "Database",
    };

    /// <summary>Type of a column, as shown after its name.</summary>
    public string TypeText => Object.Kind == DatabaseObjectKind.Column && Detail.Length > 0 ? $"({Detail})" : string.Empty;

    private static bool IsForeignKey(DatabaseObject o) =>
        o.Properties.TryGetValue(DatabaseObject.ConstraintTypeProperty, out var type) && type == "FK";

    internal static string ColumnIcon(string? dataType)
    {
        var type = dataType?.ToUpperInvariant() ?? string.Empty;
        bool Has(params string[] words) => words.Any(w => type.Contains(w, StringComparison.Ordinal));
        return Has("DATE", "TIME") ? "Calendar"
            : Has("CHAR", "TEXT", "CLOB", "STRING", "UUID", "XML", "JSON", "INTERVAL") ? "Text"
            : Has("INT", "DEC", "NUM", "REAL", "FLOA", "DOUB", "MONEY", "SERIAL", "BOOL", "BIT") ? "Number"
            : "Text";
    }

    // Folders follow the order of the explorer; a folder without objects does not show.
    private void Group()
    {
        var expanded = DisplayChildren.OfType<MetadataFolderViewModel>().ToDictionary(f => f.Name, f => f.IsExpanded);
        DisplayChildren.Clear();
        var rest = Children.ToList();
        var table = Object.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

        void Folder(string name, FolderKind kind, Func<DatabaseObject, bool> belongs, bool open = false, MetadataNodeViewModel? tablesOf = null)
        {
            var items = rest.Where(c => belongs(c.Object)).ToList();

            // The folder of tables of a schema shows even when empty: a table is created from its menu.
            if (items.Count == 0 && tablesOf is null)
            {
                return;
            }

            rest.RemoveAll(items.Contains);
            var folder = tablesOf is null
                ? new MetadataFolderViewModel(name, items) { Parent = this, Kind = kind }
                : new TablesFolderViewModel(name, items, tablesOf) { Parent = this };
            folder.IsExpanded = expanded.GetValueOrDefault(name, open);
            DisplayChildren.Add(folder);
        }

        if (table)
        {
            Folder(Strings.FolderColumns, FolderKind.Columns, o => o.Kind == DatabaseObjectKind.Column, open: true);
            Folder(Strings.FolderForeignKeys, FolderKind.ForeignKeys, o => o.Kind == DatabaseObjectKind.Constraint && IsForeignKey(o));
            Folder(Strings.FolderKeys, FolderKind.Keys, o => o.Kind == DatabaseObjectKind.Constraint);
            Folder(Strings.FolderIndexes, FolderKind.Indexes, o => o.Kind == DatabaseObjectKind.Index);
            Folder(Strings.FolderTriggers, FolderKind.Triggers, o => o.Kind == DatabaseObjectKind.Trigger);

            // A primary key the connector does not report as a constraint still shows, from its columns.
            var primary = Children.Where(c => c.Object.IsPrimaryKey == true && c.Object.Kind == DatabaseObjectKind.Column).Select(c => c.Name).ToList();
            if (primary.Count > 0 && !DisplayChildren.OfType<MetadataFolderViewModel>().Any(f => f.Name == Strings.FolderKeys))
            {
                var key = new MetadataFolderViewModel(Strings.FolderKeys, [new ExplorerLeafViewModel($"PK ({string.Join(", ", primary)})", "Key")])
                {
                    Parent = this,
                    Kind = FolderKind.Keys,
                    IsExpanded = expanded.GetValueOrDefault(Strings.FolderKeys),
                };
                DisplayChildren.Insert(Math.Min(1, DisplayChildren.Count), key);
            }
        }
        else
        {
            Folder(Strings.FolderTables, FolderKind.Other, o => o.Kind == DatabaseObjectKind.Table, tablesOf: Object.Kind == DatabaseObjectKind.Schema ? this : null);
            Folder(Strings.FolderViews, FolderKind.Views, o => o.Kind is DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView);
            Folder(Strings.FolderCollections, FolderKind.Other, o => o.Kind == DatabaseObjectKind.Collection);
            Folder(Strings.FolderIndexes, FolderKind.Indexes, o => o.Kind == DatabaseObjectKind.Index);
            Folder(Strings.FolderSequences, FolderKind.Other, o => o.Kind == DatabaseObjectKind.Sequence);
            Folder(Strings.FolderRoutines, FolderKind.Other, o => o.Kind is DatabaseObjectKind.Procedure or DatabaseObjectKind.Function);
            Folder(Strings.FolderTriggers, FolderKind.Triggers, o => o.Kind == DatabaseObjectKind.Trigger);
        }

        foreach (var other in rest)
        {
            DisplayChildren.Add(other);
        }
    }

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

    private protected override void OnExpandedChanged(bool expanded)
    {
        if (expanded && !_loaded)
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
        if (_owner?.HiddenTables.Contains(Object.Id) == true)
        {
            IsVisible = false;
            return false;
        }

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

        foreach (var folder in DisplayChildren.OfType<MetadataFolderViewModel>())
        {
            folder.ApplyVisibility(filter.Length > 0 && !matches);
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

        Group();
        _owner.ReapplyFilter();
    }
}
