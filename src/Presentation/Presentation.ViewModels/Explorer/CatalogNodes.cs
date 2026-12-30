using System.Collections.ObjectModel;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>A catalog folder of a connection (ADR-MDA-071): read when first expanded.</summary>
public sealed class CatalogFolderViewModel : ExplorerItemViewModel
{
    private readonly Func<Task<Result<CatalogListing>>> _read;
    private bool _requested;
    private int _version;

    private readonly Func<CatalogFolderViewModel, CatalogItem, ExplorerItemViewModel?>? _node;

    internal CatalogFolderViewModel(
        SessionWorkspaceViewModel workspace, CatalogFolder folder, Func<Task<Result<CatalogListing>>> read,
        Func<CatalogFolderViewModel, CatalogItem, ExplorerItemViewModel?>? node = null)
    {
        _node = node;
        Workspace = workspace;
        Folder = folder;
        _read = read;
        Items.Add(new ExplorerLeafViewModel(Strings.WorkspaceLoading, "Database"));
    }

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>What the connector declares of the folder.</summary>
    public CatalogFolder Folder { get; }

    /// <summary>Folder name.</summary>
    public string Name => Strings.Catalog("Folder_" + Folder.Kind, Folder.Kind.ToString());

    /// <summary>The objects, or the line that says why they could not be read.</summary>
    public ObservableCollection<ExplorerItemViewModel> Items { get; } = [];

    /// <summary>Whether something can be created here.</summary>
    public bool CanCreate => !Workspace.IsReadOnly && Folder.Actions.Any(a => !a.OnItem);

    /// <summary>Explains an empty folder.</summary>
    public string? EmptyTip => _loaded && Items.Count == 0 ? Strings.FolderEmptyTip : null;

    /// <summary>Task of the last read, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    private bool _loaded;

    private protected override void OnExpandedChanged(bool expanded)
    {
        if (expanded && !_requested)
        {
            _ = ReloadAsync();
        }
    }

    /// <summary>Reads the folder again.</summary>
    public Task ReloadAsync()
    {
        _requested = true;
        return Loading = LoadAsync();
    }

    // A line that goes away stops following its session.
    internal void ReleaseDatabases()
    {
        foreach (var node in Items.OfType<DatabaseNodeViewModel>())
        {
            node.Attach(null);
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_version;
        var listing = await _read();
        if (version != _version)
        {
            return;
        }

        ReleaseDatabases();
        Items.Clear();
        if (listing.IsFailure)
        {
            // Never an empty folder; opening it again reads again.
            _requested = false;
            _loaded = false;
            Items.Add(new ExplorerLeafViewModel(Messages.Translate(listing.Error?.Message) ?? Strings.WorkspaceLoading, "Close"));
        }
        else
        {
            foreach (var item in listing.Value.Items)
            {
                Items.Add(_node?.Invoke(this, item) ?? new CatalogItemViewModel(this, item));
            }

            if (listing.Value.Truncated)
            {
                Items.Add(new ExplorerLeafViewModel(Strings.Format(Strings.ExplorerTruncated, listing.Value.Items.Count), "Filter"));
            }

            _loaded = true;
        }

        OnPropertyChanged(nameof(EmptyTip));
    }
}

/// <summary>An object of a catalog folder.</summary>
public sealed class CatalogItemViewModel : ExplorerItemViewModel
{
    internal CatalogItemViewModel(CatalogFolderViewModel folder, CatalogItem item)
    {
        Folder = folder;
        Item = item;
    }

    /// <summary>The folder.</summary>
    public CatalogFolderViewModel Folder { get; }

    /// <summary>What the server said.</summary>
    public CatalogItem Item { get; }

    /// <summary>Name.</summary>
    public string Name => Item.Name;

    /// <summary>"disabled" for one that is off.</summary>
    public string StateText => Item.Enabled == false ? Strings.CatalogDisabled : string.Empty;
}

/// <summary>"Informações do sistema" or "Administrar": folders and links under one line.</summary>
public sealed class CatalogGroupViewModel : ExplorerItemViewModel
{
    internal CatalogGroupViewModel(string name, string icon, IReadOnlyList<ExplorerItemViewModel> items)
    {
        Name = name;
        Icon = icon;
        Items = items;
    }

    /// <summary>Name.</summary>
    public string Name { get; }

    /// <summary>Icon name.</summary>
    public string Icon { get; }

    /// <summary>Folders and links.</summary>
    public IReadOnlyList<ExplorerItemViewModel> Items { get; }
}

/// <summary>Where a link of "Administrar" goes.</summary>
public enum CatalogLinkTarget
{
    /// <summary>The saved tasks.</summary>
    Tasks,

    /// <summary>The sessions page.</summary>
    Sessions,

    /// <summary>The locks, on the sessions page.</summary>
    Locks,
}

/// <summary>A line of "Administrar" that opens a window or a page.</summary>
public sealed class CatalogLinkViewModel : ExplorerItemViewModel
{
    internal CatalogLinkViewModel(SessionWorkspaceViewModel workspace, CatalogLinkTarget target)
    {
        Workspace = workspace;
        Target = target;
    }

    /// <summary>The session.</summary>
    public SessionWorkspaceViewModel Workspace { get; }

    /// <summary>What it opens.</summary>
    public CatalogLinkTarget Target { get; }

    /// <summary>Text.</summary>
    public string Name => Target switch
    {
        CatalogLinkTarget.Tasks => Strings.CatalogTasks,
        CatalogLinkTarget.Sessions => Strings.CatalogSessions,
        _ => Strings.CatalogLocks,
    };

    /// <summary>Icon name.</summary>
    public string Icon => Target switch
    {
        CatalogLinkTarget.Tasks => "Script",
        CatalogLinkTarget.Sessions => "Database",
        _ => "Key",
    };
}
