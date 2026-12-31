using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Abstractions.Connectors;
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
    private bool _failed;
    private readonly Dictionary<SchemaFolder, LazyObjectsFolderViewModel> _lazy = [];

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

    /// <summary>Whether it is a table whose data is in the database: only these can be changed or receive data.</summary>
    public bool IsLocalTable => IsTable && !Object.IsForeign;

    /// <summary>Whether it is a schema.</summary>
    public bool IsSchema => Object.Kind == DatabaseObjectKind.Schema;

    /// <summary>Whether it is a view or a materialized view.</summary>
    public bool IsViewObject => Object.Kind is DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

    /// <summary>The session that loaded the object.</summary>
    public SessionWorkspaceViewModel? Session => Owner;

    /// <summary>Whether the object is a column of a table.</summary>
    public bool IsColumn => Object.Kind == DatabaseObjectKind.Column;

    /// <summary>The database object.</summary>
    public DatabaseObject Object { get; }

    /// <summary>Whether this is the "loading" placeholder.</summary>
    public bool IsPlaceholder { get; }

    /// <summary>Text shown in the tree.</summary>
    public string Name => IsPlaceholder
        ? Strings.WorkspaceLoading
        : ShowTable && Object.Properties.TryGetValue(DatabaseObject.TableProperty, out var table) && table is not null
            ? Strings.Format(Strings.IndexOfTable, Object.Name, table)
            : Object.Name;

    /// <summary>Whether the name says which table the index is of: in the folder of indexes of a schema.</summary>
    internal bool ShowTable { get; set; }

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
        DatabaseObjectKind.Procedure or DatabaseObjectKind.Function or DatabaseObjectKind.Aggregate or DatabaseObjectKind.Package => "Script",
        DatabaseObjectKind.DataType => "Text",
        DatabaseObjectKind.Synonym => "Link",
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

    /// <summary>Whether the children were read, or are being read.</summary>
    internal bool HasLoaded => _loaded;

    // Folders follow the order of the explorer. A folder without objects shows only when the connector declares it.
    private void Group()
    {
        var expanded = DisplayChildren.OfType<MetadataFolderViewModel>().ToDictionary(f => f.Name, f => f.IsExpanded);
        var schemas = DisplayChildren.OfType<SchemasFolderViewModel>().FirstOrDefault();
        DisplayChildren.Clear();
        var table = Object.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;
        if (!table && Object.Kind == DatabaseObjectKind.Catalog && _owner!.Layout.HasSchemas && Children.Any(c => c.Object.Kind == DatabaseObjectKind.Schema))
        {
            schemas ??= new SchemasFolderViewModel(_owner, this);
            schemas.Show(Children.Where(c => c.Object.Kind == DatabaseObjectKind.Schema));
            DisplayChildren.Add(schemas);
            foreach (var other in Children.Where(c => c.Object.Kind != DatabaseObjectKind.Schema))
            {
                DisplayChildren.Add(other);
            }

            return;
        }

        if (!table)
        {
            // A schema, or a database that holds the objects itself (a Cassandra keyspace).
            var container = Object.Kind == DatabaseObjectKind.Schema
                || (Object.Kind == DatabaseObjectKind.Catalog && !Children.Any(c => c.Object.Kind == DatabaseObjectKind.Schema));
            var declared = container ? _owner!.Layout.Folders : [];
            foreach (var (folder, kind) in LazyObjectsFolderViewModel.LazyFolders)
            {
                if (declared.Contains(folder) && !_lazy.ContainsKey(folder))
                {
                    _lazy[folder] = new LazyObjectsFolderViewModel(_owner!, this, kind);
                }
            }

            foreach (var line in GroupObjects(Children, declared, this, _owner!, expanded, _lazy))
            {
                DisplayChildren.Add(line);
            }

            return;
        }

        var rest = Children.ToList();
        void Folder(string name, FolderKind kind, Func<DatabaseObject, bool> belongs, bool open = false)
        {
            var items = rest.Where(c => belongs(c.Object)).ToList();
            if (items.Count == 0)
            {
                return;
            }

            rest.RemoveAll(c => belongs(c.Object));
            DisplayChildren.Add(new MetadataFolderViewModel(name, items) { Parent = this, Kind = kind, IsExpanded = expanded.GetValueOrDefault(name, open) });
        }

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

        foreach (var other in rest)
        {
            DisplayChildren.Add(other);
        }
    }

    /// <summary>
    /// The objects of a schema or database in folders, followed by the objects no folder takes. <paramref name="parent"/> is
    /// <c>null</c> for a connector whose objects are at the root.
    /// </summary>
    internal static List<ViewModelBase> GroupObjects(
        IEnumerable<MetadataNodeViewModel> objects,
        IReadOnlyList<SchemaFolder> declared,
        MetadataNodeViewModel? parent,
        SessionWorkspaceViewModel owner,
        IReadOnlyDictionary<string, bool> expanded,
        IReadOnlyDictionary<SchemaFolder, LazyObjectsFolderViewModel> lazy)
    {
        var rest = objects.ToList();
        var lines = new List<ViewModelBase>();

        void Folder(string name, FolderKind kind, SchemaFolder? folderKind, Func<DatabaseObject, bool> belongs)
        {
            var items = rest.Where(c => belongs(c.Object)).ToList();

            // The folder of tables of a schema shows even when empty: a table is created from its menu.
            var tablesOf = folderKind == SchemaFolder.Tables && parent?.Object.Kind == DatabaseObjectKind.Schema ? parent : null;
            if (items.Count == 0 && tablesOf is null && !(folderKind is { } f && declared.Contains(f)))
            {
                return;
            }

            rest.RemoveAll(c => belongs(c.Object));
            // A database without schemas has its folder of tables at the root, with the same menu.
            var folder = tablesOf is null && !(folderKind == SchemaFolder.Tables && parent is null)
                ? new MetadataFolderViewModel(name, items) { Parent = parent, Session = owner, Kind = kind, IsTablesFolder = folderKind == SchemaFolder.Tables }
                : new TablesFolderViewModel(name, items, tablesOf) { Parent = parent, Session = owner, IsTablesFolder = true };
            folder.IsExpanded = expanded.GetValueOrDefault(name);
            lines.Add(folder);
        }

        bool Lazy(SchemaFolder folder)
        {
            if (!declared.Contains(folder) || !lazy.TryGetValue(folder, out var line))
            {
                return false;
            }

            lines.Add(line);
            return true;
        }

        Folder(Strings.FolderTables, FolderKind.Other, SchemaFolder.Tables, o => o.Kind == DatabaseObjectKind.Table && !o.IsForeign);
        Folder(Strings.FolderForeignTables, FolderKind.Other, SchemaFolder.ForeignTables, o => o.Kind == DatabaseObjectKind.Table);
        Folder(Strings.FolderViews, FolderKind.Views, SchemaFolder.Views, o => o.Kind == DatabaseObjectKind.View);
        Folder(Strings.FolderMaterializedViews, FolderKind.Other, SchemaFolder.MaterializedViews, o => o.Kind == DatabaseObjectKind.MaterializedView);
        Folder(Strings.FolderCollections, FolderKind.Other, null, o => o.Kind == DatabaseObjectKind.Collection);
        if (!Lazy(SchemaFolder.Indexes))
        {
            Folder(Strings.FolderIndexes, FolderKind.Indexes, null, o => o.Kind == DatabaseObjectKind.Index);
        }

        Folder(Strings.FolderFunctions, FolderKind.Functions, SchemaFolder.Functions, o => o.Kind == DatabaseObjectKind.Function);
        Folder(Strings.FolderProcedures, FolderKind.Procedures, SchemaFolder.Procedures, o => o.Kind == DatabaseObjectKind.Procedure);
        Lazy(SchemaFolder.Packages);
        Folder(Strings.FolderSequences, FolderKind.Sequences, SchemaFolder.Sequences, o => o.Kind == DatabaseObjectKind.Sequence);
        Lazy(SchemaFolder.DataTypes);
        Lazy(SchemaFolder.Aggregates);
        Lazy(SchemaFolder.Synonyms);
        if (!Lazy(SchemaFolder.Triggers))
        {
            Folder(Strings.FolderTriggers, FolderKind.Triggers, null, o => o.Kind == DatabaseObjectKind.Trigger);
        }


        lines.AddRange(rest);
        return lines;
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
        Loading = ReloadAsync();
        return Loading;
    }

    // The folders read on their own are read after the objects: one catalog read at a time.
    private async Task ReloadAsync()
    {
        await LoadAsync();
        if (Object.Kind is DatabaseObjectKind.Table or DatabaseObjectKind.MaterializedView or DatabaseObjectKind.View)
        {
            await _owner!.InvalidateTableFoldersOfAsync(this);
        }
        else
        {
            foreach (var folder in _lazy.Values)
            {
                await folder.InvalidateAsync();
            }
        }
    }

    /// <summary>Forgets the folders of indexes and triggers of the schema or database, when it has them: one read at a time.</summary>
    internal async Task InvalidateTableFoldersAsync()
    {
        foreach (var folder in new[] { SchemaFolder.Indexes, SchemaFolder.Triggers })
        {
            if (_lazy.TryGetValue(folder, out var line))
            {
                await line.InvalidateAsync();
            }
        }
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
        // The index of a table the panel does not show is hidden with it.
        if (_owner?.HiddenTables.Contains(Object.Id) == true || (ShowTable && Object.ParentId is { } of && _owner?.HiddenTables.Contains(of) == true))
        {
            IsVisible = false;
            return false;
        }

        var matches = filter.Length == 0 || ancestorMatches
            || (!IsPlaceholder && Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        var childMatches = false;
        foreach (var child in Children)
        {
            childMatches |= child.ApplyFilter(filter, matches) && !child.IsPlaceholder;
        }

        foreach (var lazy in _lazy.Values.SelectMany(f => f.Objects))
        {
            childMatches |= lazy.ApplyFilter(filter, matches);
        }

        if (filter.Length > 0 && !matches && childMatches && _loaded)
        {
            IsExpanded = true;
        }

        foreach (var folder in DisplayChildren.OfType<MetadataFolderViewModel>())
        {
            folder.ApplyVisibility(filter.Length > 0 && !matches);
        }

        foreach (var schemas in DisplayChildren.OfType<SchemasFolderViewModel>())
        {
            schemas.ApplyVisibility(filter.Length > 0 && !matches);
        }

        // A filter never hides a failed read: what it would have found is unknown.
        IsVisible = matches || childMatches || _failed || _lazy.Values.Any(f => f.Failed);
        return IsVisible;
    }

    private static bool HasChildren(DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Server or DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema
            or DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

    private async Task LoadAsync()
    {
        var children = await _owner!.LoadChildrenAsync(this);
        _failed = children.Error is not null;
        Children.Clear();
        foreach (var child in children.Nodes)
        {
            Children.Add(child);
        }

        if (children.Error is { } error)
        {
            // Never shown as empty folders; expanding again reads again.
            DisplayChildren.Clear();
            DisplayChildren.Add(new ExplorerLeafViewModel(error, "Close"));
            _loaded = false;
        }
        else
        {
            Group();
            if (children.Truncated)
            {
                DisplayChildren.Add(new ExplorerLeafViewModel(Strings.Format(Strings.ExplorerTruncated, SessionWorkspaceViewModel.MetadataLimit), "Filter"));
            }
        }

        _owner.ReapplyFilter();
    }
}

/// <summary>What was read under a node, or at the root.</summary>
/// <param name="Nodes">The objects.</param>
/// <param name="Error">Why they could not be read, or <c>null</c>.</param>
/// <param name="Truncated">Whether there are more objects than these.</param>
internal sealed record LoadedObjects(IReadOnlyList<MetadataNodeViewModel> Nodes, string? Error, bool Truncated);
