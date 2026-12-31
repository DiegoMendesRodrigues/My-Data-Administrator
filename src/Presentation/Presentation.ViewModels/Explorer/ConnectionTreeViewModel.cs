using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Access;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Catalog;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>
/// The "Conexões" panel: the saved connections by group and, under each open one, the objects of its session. Expanding a
/// connection connects. The session is the workspace of the central area: the tree shows its objects, it keeps no copy.
/// </summary>
public sealed partial class ConnectionTreeViewModel : ViewModelBase
{
    private readonly ConnectionsViewModel _connections;
    private readonly WorkspaceHost _workspaces;
    private readonly Dictionary<Guid, ConnectionNodeViewModel> _nodes = [];
    private readonly Dictionary<string, bool> _closedGroups = [];
    private HashSet<Guid> _hidden = [];
    private List<string> _groups = [];
    private HashSet<string> _hiddenGroups = new(StringComparer.CurrentCultureIgnoreCase);
    private string? _filterNote;
    private HashSet<string> _relational = new(StringComparer.Ordinal);
    private HashSet<string> _vacuumTable = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, ConnectorDto> _connectorInfo = new Dictionary<string, ConnectorDto>(StringComparer.Ordinal);
    private HashSet<string> _schemas = new(StringComparer.Ordinal);
    private HashSet<string> _vacuumDatabase = new(StringComparer.Ordinal);
    private HashSet<string> _accessRead = new(StringComparer.Ordinal);
    private HashSet<string> _monitoring = new(StringComparer.Ordinal);
    private HashSet<string> _debugging = new(StringComparer.Ordinal);
    private Dictionary<string, string> _defaultDatabases = new(StringComparer.Ordinal);
    private Dictionary<string, IReadOnlyList<CatalogFolder>> _catalog = new(StringComparer.Ordinal);

    /// <summary>Creates the panel.</summary>
    public ConnectionTreeViewModel(ConnectionsViewModel connections, WorkspaceHost workspaces)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(workspaces);
        _connections = connections;
        _workspaces = workspaces;
        connections.Connections.CollectionChanged += OnConnectionsChanged;
        workspaces.Opened += (_, workspace) => Follow(workspace);
        workspaces.Closed += (_, workspace) =>
        {
            SelectedItem = null;
            if (ReferenceEquals(CopiedTable?.Owner, workspace))
            {
                // It cannot be pasted any more, and it would keep the closed session in memory.
                CopiedTable = null;
            }

            Follow(workspace);
        };
        Rebuild();
    }

    /// <summary>Group folders and connections without a group.</summary>
    public ObservableCollection<ExplorerItemViewModel> Items { get; } = [];

    /// <summary>Text the connection names must contain; in open connections that do not, it looks in the loaded objects.</summary>
    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>The selected line.</summary>
    [ObservableProperty]
    private ViewModelBase? _selectedItem;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Panel title.</summary>
    public string Title => Strings.NavConnections;

    /// <summary>"3 of 5" while a filter hides connections; <c>null</c> when all show.</summary>
    public string? FilterNote
    {
        get => _filterNote;
        private set
        {
            if (SetProperty(ref _filterNote, value))
            {
                OnPropertyChanged(nameof(IsFiltered));
            }
        }
    }

    /// <summary>Whether a filter hides connections.</summary>
    public bool IsFiltered => FilterNote is not null;
#pragma warning restore CA1822

    /// <summary>The saved connections and whether the panel shows each one, for the filter window.</summary>
    public IReadOnlyList<ConnectionChoiceViewModel> Choices() =>
        [.. _connections.Connections.Select(c => new ConnectionChoiceViewModel(c.Id, c.Name, !_hidden.Contains(c.Id)))];

    /// <summary>Shows only the chosen connections; one with an open session stays visible.</summary>
    public async Task ShowAsync(IReadOnlyList<ConnectionChoiceViewModel> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        _hidden = [.. choices.Where(c => !c.IsShown).Select(c => c.Id)];
        Rebuild();
        await _connections.SaveHiddenAsync([.. _hidden]);
    }

    /// <summary>Whether the filter hides any connection, even one that stays visible because it is open.</summary>
    public bool HasHidden => _hidden.Count > 0;

    /// <summary>Shows every connection again.</summary>
    public Task ClearFilterAsync() => ShowAsync([.. Choices().Select(c => new ConnectionChoiceViewModel(c.Id, c.Name, true))]);

    /// <summary>Reads which connections were hidden before, and the saved groups.</summary>
    public async Task LoadHiddenAsync()
    {
        _hidden = [.. await _connections.LoadHiddenAsync()];
        _groups = [.. await _connections.LoadGroupsAsync()];
        var connectors = await _connections.ListConnectorsAsync();
        _relational = connectors.Where(c => c.Family == "Relational").Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _schemas = connectors.Where(c => c.SchemaActions).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _connectorInfo = connectors.ToDictionary(c => c.Id, StringComparer.Ordinal);
        _vacuumTable = connectors.Where(c => c.VacuumTable).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _vacuumDatabase = connectors.Where(c => c.VacuumDatabase).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _accessRead = connectors.Where(c => c.AccessRead).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _monitoring = connectors.Where(c => c.Monitoring).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _debugging = connectors.Where(c => c.Debugging).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _defaultDatabases = connectors.Where(c => c.DefaultDatabase is not null).ToDictionary(c => c.Id, c => c.DefaultDatabase!, StringComparer.Ordinal);
        _catalog = connectors.Where(c => c.CatalogFolders is { Count: > 0 }).ToDictionary(c => c.Id, c => c.CatalogFolders!, StringComparer.Ordinal);
        _hiddenGroups = new(await _connections.LoadHiddenGroupsAsync(), StringComparer.CurrentCultureIgnoreCase);
        if (_hidden.Count > 0 || _groups.Count > 0 || _hiddenGroups.Count > 0)
        {
            Rebuild();
        }
    }

    /// <summary>Whether the connector has structures to model, compare and import into.</summary>
    public bool IsRelational(string connectorId) => _relational.Contains(connectorId);

    /// <summary>Whether routines of this connector can be debugged.</summary>
    public bool CanDebug(string connectorId) => _debugging.Contains(connectorId);

    /// <summary>Whether schemas of this connector can be created and dropped.</summary>
    public bool CanChangeSchemas(string connectorId) => _schemas.Contains(connectorId);

    /// <summary>Whether objects of this kind can be dropped with this connector.</summary>
    public bool CanDropObject(string connectorId, DatabaseObjectKind kind) =>
        _connectorInfo.TryGetValue(connectorId, out var info) && info.DroppableKinds.Contains(kind);

    /// <summary>Whether the definition of objects of this kind can be edited with this connector.</summary>
    public bool CanEditDefinition(string connectorId, DatabaseObjectKind kind) =>
        _connectorInfo.TryGetValue(connectorId, out var info) && info.EditableKinds.Contains(kind);

    /// <summary>Whether sequences of this connector can be altered.</summary>
    public bool CanAlterSequence(string connectorId) =>
        _connectorInfo.TryGetValue(connectorId, out var info) && info.Sequences.HasFlag(SequenceOptions.Alter);

    /// <summary>The model of a new routine for this connector, to be completed in the editor.</summary>
    public string? RoutineTemplate(string connectorId, DatabaseObjectKind kind) =>
        _connectorInfo.TryGetValue(connectorId, out var info) && info.RoutineTemplates.TryGetValue(kind, out var template) ? template : null;

    /// <summary>Whether materialized views of this connector can be refreshed.</summary>
    public bool CanRefreshView(string connectorId) => _connectorInfo.TryGetValue(connectorId, out var info) && info.RefreshesViews;

    /// <summary>Whether a table of this connector can be vacuumed.</summary>
    public bool CanVacuumTable(string connectorId) => _vacuumTable.Contains(connectorId);

    /// <summary>Whether a database of this connector can be vacuumed.</summary>
    public bool CanVacuumDatabase(string connectorId) => _vacuumDatabase.Contains(connectorId);

    /// <summary>Whether users and roles of this connector can be seen.</summary>
    public bool CanReadAccess(string connectorId) => _accessRead.Contains(connectorId);

    /// <summary>The "Segurança" folder of an open session: users and roles, read when expanded.</summary>
    internal SecurityFolderViewModel SecurityFolder(SessionWorkspaceViewModel workspace)
    {
        return new SecurityFolderViewModel(workspace, () => _connections.UseCases.RunAsync<IAccessControlUseCases, Result<IReadOnlyList<PrincipalDto>>>(
            uc => uc.ListPrincipalsAsync(workspace.Session.SessionId.Value, CancellationToken.None)));
    }

    /// <summary>
    /// The catalog nodes of an open session (ADR-MDA-071): the databases folder, the other folders of the database, system
    /// information and administration.
    /// </summary>
    internal (CatalogFolderViewModel? Databases, IReadOnlyList<ExplorerItemViewModel> After) CatalogNodes(SessionWorkspaceViewModel workspace)
    {
        var folders = _catalog.GetValueOrDefault(workspace.Profile.ConnectorId) ?? [];
        CatalogFolderViewModel Node(CatalogFolder folder) => CatalogNode(
            workspace, folder, folder.Kind == CatalogFolderKind.Databases ? OtherDatabases(workspace) : null);

        var database = folders.Where(f => f.Group == CatalogGroup.Database).ToList();
        var first = database.FirstOrDefault(f => f.Kind == CatalogFolderKind.Databases);
        var after = new List<ExplorerItemViewModel>(database.Where(f => f != first).Select(Node));
        var information = folders.Where(f => f.Group == CatalogGroup.SystemInfo).Select(Node).ToList<ExplorerItemViewModel>();
        if (information.Count > 0)
        {
            after.Add(new CatalogGroupViewModel(Strings.CatalogSystemInfo, "Filter", information));
        }

        if (IsRelational(workspace.Profile.ConnectorId) || folders.Any(f => f.Group == CatalogGroup.Administer))
        {
            var administer = new List<ExplorerItemViewModel>();
            if (IsRelational(workspace.Profile.ConnectorId))
            {
                administer.Add(new CatalogLinkViewModel(workspace, CatalogLinkTarget.Tasks));
            }

            if (_monitoring.Contains(workspace.Profile.ConnectorId))
            {
                administer.Add(new CatalogLinkViewModel(workspace, CatalogLinkTarget.Sessions));
                administer.Add(new CatalogLinkViewModel(workspace, CatalogLinkTarget.Locks));
            }

            administer.AddRange(folders.Where(f => f.Group == CatalogGroup.Administer).Select(Node));
            after.Add(new CatalogGroupViewModel(Strings.CatalogAdminister, "Database", administer));
        }

        return (first is null ? null : Node(first), after);
    }

    /// <summary>The folders of the catalog that belong to one database: what a line of another database shows.</summary>
    internal IReadOnlyList<ExplorerItemViewModel> DatabaseCatalogNodes(SessionWorkspaceViewModel workspace) =>
        [.. (_catalog.GetValueOrDefault(workspace.Profile.ConnectorId) ?? [])
            .Where(f => f.Group == CatalogGroup.Database && f.Kind != CatalogFolderKind.Databases)
            .Select(f => CatalogNode(workspace, f, null))];

    private CatalogFolderViewModel CatalogNode(
        SessionWorkspaceViewModel workspace, CatalogFolder folder, Func<CatalogFolderViewModel, CatalogItem, ExplorerItemViewModel?>? node) =>
        new(
            workspace,
            folder,
            () =>
            {
                var id = workspace.Session.SessionId.Value;
                var kind = folder.Kind;
                return _connections.UseCases.RunAsync<ICatalogUseCases, Result<CatalogListing>>(uc => uc.ListAsync(id, kind, CancellationToken.None));
            },
            node);

    // Where the connector opens other databases, each one but the session's own can be browsed (ADR-MDA-072).
    private Func<CatalogFolderViewModel, CatalogItem, ExplorerItemViewModel?>? OtherDatabases(SessionWorkspaceViewModel workspace)
    {
        if (!_defaultDatabases.TryGetValue(workspace.Profile.ConnectorId, out var fallback))
        {
            return null;
        }

        var own = workspace.Profile.DatabaseOrCatalog is { Length: > 0 } named ? named : fallback;
        return (folder, item) => item.Name == own ? null : new DatabaseNodeViewModel(this, folder, item);
    }

    /// <summary>The saved tasks of a connection.</summary>
    public SavedTasksViewModel Tasks(SessionWorkspaceViewModel workspace) => new(_connections.UseCases, workspace);

    /// <summary>The window of an object of the catalog, or the form that creates one.</summary>
    public CatalogDialogViewModel Dialog(CatalogFolderViewModel folder, CatalogItemViewModel? item)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return new CatalogDialogViewModel(_connections.UseCases, folder, item?.Item);
    }

    /// <summary>Changes the name of a connection.</summary>
    public async Task RenameConnectionAsync(ConnectionNodeViewModel node, string name)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (await _connections.RenameAsync(node.Item.Id, name.Trim()) is { } failure)
        {
            UserNotices.Post(true, failure);
        }
    }

    /// <summary>The session of a connection, opening it first when needed; <c>null</c> when it does not open.</summary>
    public async Task<SessionWorkspaceViewModel?> EnsureSessionAsync(ConnectionNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Workspace is null)
        {
            await ConnectAsync(node);
        }

        if (node.Workspace is null && node.Item.Status is { Length: > 0 } why)
        {
            UserNotices.Post(true, why);
        }

        return node.Workspace;
    }

    /// <summary>Why <paramref name="name"/> cannot be the name of a new group, or <c>null</c> when it can.</summary>
    public string? GroupNameProblem(string name, string? current = null)
    {
        var wanted = name?.Trim() ?? string.Empty;
        if (wanted.Length == 0)
        {
            return Strings.GroupNameRequired;
        }

        if (wanted.Length > ConnectionProfile.MaxGroupLength)
        {
            return Strings.Format(Strings.GroupNameTooLong, ConnectionProfile.MaxGroupLength);
        }

        return !Same(wanted, current) && AllGroups().Any(g => Same(g, wanted)) ? Strings.GroupNameTaken : null;
    }

    /// <summary>Creates an empty group.</summary>
    public async Task CreateGroupAsync(string name)
    {
        if (GroupNameProblem(name) is { } problem)
        {
            UserNotices.Post(true, problem);
            return;
        }

        _groups = [.. AllGroups(), name.Trim()];
        Rebuild();
        await _connections.SaveGroupsAsync(_groups);
    }

    /// <summary>Gives a group another name, keeping its connections in it.</summary>
    public async Task RenameGroupAsync(string group, string name)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (GroupNameProblem(name, group) is { } problem)
        {
            UserNotices.Post(true, problem);
            return;
        }

        var wanted = name.Trim();
        var members = MembersOf(group);
        _closedGroups[wanted] = Items.OfType<ConnectionFolderViewModel>().Any(f => Same(f.Name, group) && !f.IsExpanded);
        _groups = [.. AllGroups().Where(g => !Same(g, group)), wanted];
        if (_hiddenGroups.Remove(group))
        {
            _hiddenGroups.Add(wanted);
            await _connections.SaveHiddenGroupsAsync([.. _hiddenGroups]);
        }

        await _connections.SaveGroupsAsync(_groups);
        if (await _connections.MoveToGroupAsync(members, wanted) is { } failure)
        {
            // Some stayed under the old name: it is a group again.
            _groups = [.. AllGroups()];
            await _connections.SaveGroupsAsync(_groups);
            UserNotices.Post(true, failure);
        }

        Rebuild();
    }

    /// <summary>Removes a group that has no connection.</summary>
    public async Task DeleteGroupAsync(string group)
    {
        if (MembersOf(group).Count > 0)
        {
            return;
        }

        _groups = [.. AllGroups().Where(g => !Same(g, group))];
        _hiddenGroups.Remove(group);
        Rebuild();
        await _connections.SaveGroupsAsync(_groups);
        await _connections.SaveHiddenGroupsAsync([.. _hiddenGroups]);
    }

    /// <summary>Every group and how many connections it has, by name.</summary>
    public IReadOnlyList<(string Name, int Connections)> GroupSummaries() =>
        [.. AllGroups().Order(StringComparer.CurrentCultureIgnoreCase).Select(g => (g, MembersOf(g).Count))];

    /// <summary>Moves a connection to a group (drag and drop).</summary>
    public async Task MoveAsync(ConnectionNodeViewModel node, ConnectionFolderViewModel target)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(target);
        if (Same(node.Item.Group, target.Name))
        {
            return;
        }

        // The group it leaves stays, even when it becomes empty.
        _groups = [.. AllGroups()];
        await _connections.SaveGroupsAsync(_groups);
        if (await _connections.MoveToGroupAsync([node.Item.Id], target.Name) is { } failure)
        {
            UserNotices.Post(true, failure);
        }
    }

    /// <summary>The groups and whether the panel shows each one, for the filter window.</summary>
    public IReadOnlyList<ConnectionChoiceViewModel> GroupChoices() =>
        [.. GroupSummaries().Select(g => new ConnectionChoiceViewModel(Guid.NewGuid(), g.Name, !_hiddenGroups.Contains(g.Name)))];

    /// <summary>Shows only the chosen groups; one with an open session stays visible.</summary>
    public async Task ShowGroupsAsync(IReadOnlyList<ConnectionChoiceViewModel> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        _hiddenGroups = new(choices.Where(c => !c.IsShown).Select(c => c.Name), StringComparer.CurrentCultureIgnoreCase);
        Rebuild();
        await _connections.SaveHiddenGroupsAsync([.. _hiddenGroups]);
    }

    /// <summary>Whether the filter hides any group.</summary>
    public bool HasHiddenGroups => _hiddenGroups.Count > 0;

    /// <summary>Shows every group again.</summary>
    public Task ClearGroupFilterAsync() => ShowGroupsAsync([]);

    private static bool Same(string? first, string? second) => string.Equals(first, second, StringComparison.CurrentCultureIgnoreCase);

    private List<Guid> MembersOf(string group) => [.. _connections.Connections.Where(c => Same(c.Group, group)).Select(c => c.Id)];

    // The saved groups and the ones connections are in.
    private IEnumerable<string> AllGroups() => _groups
        .Concat(_connections.Connections.Select(c => c.Group).OfType<string>().Where(g => g.Length > 0))
        .Distinct(StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Opens the session of a connection, without leaving the page.</summary>
    public Task ConnectAsync(ConnectionNodeViewModel node) => _connections.OpenAsync(node.Item, forceNew: false, activate: false);

    /// <summary>Shows the SQL editor of a connection, connecting first when needed.</summary>
    [RelayCommand]
    private async Task OpenEditorAsync(SessionNodeViewModel? node)
    {
        if (node is null)
        {
            return;
        }

        if (node.Workspace is null)
        {
            await node.ConnectAsync();
        }

        if (node.Workspace is { } workspace)
        {
            if (!workspace.HasTabs)
            {
                workspace.NewTabCommand.Execute(null);
            }

            _workspaces.Activate(workspace);
        }
    }

    /// <summary>The tables of a schema and whether the panel shows each one, for the filter window.</summary>
    public IReadOnlyList<ConnectionChoiceViewModel> TableChoices(MetadataFolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return [.. folder.Items.OfType<MetadataNodeViewModel>().Select(n => new ConnectionChoiceViewModel(Guid.NewGuid(), n.Name, n.Owner?.HiddenTables.Contains(n.Object.Id) != true))];
    }

    /// <summary>Shows only the chosen tables of a schema, while the session is open.</summary>
    public void ShowTables(MetadataFolderViewModel folder, IReadOnlyList<ConnectionChoiceViewModel> choices)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(choices);
        if (folder.Owner is not { } owner)
        {
            return;
        }

        var shown = choices.Where(c => c.IsShown).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var node in folder.Items.OfType<MetadataNodeViewModel>())
        {
            if (shown.Contains(node.Name))
            {
                owner.HiddenTables.Remove(node.Object.Id);
            }
            else
            {
                owner.HiddenTables.Add(node.Object.Id);
            }
        }

        owner.ReapplyFilter();
    }

    /// <summary>Shows every table of a schema again and opens its folder.</summary>
    public void ShowAllTables(MetadataFolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ShowTables(folder, [.. TableChoices(folder).Select(c => new ConnectionChoiceViewModel(c.Id, c.Name, true))]);
        Filter = string.Empty;
        folder.IsExpanded = true;
    }

    /// <summary>Reads the tables of a schema again.</summary>
    public Task RefreshTablesAsync(MetadataFolderViewModel folder) =>
        folder is LazyObjectsFolderViewModel lazy ? lazy.ReloadAsync()
        : folder?.Parent?.ReloadChildrenAsync() ?? folder?.Owner?.RefreshObjectsAsync() ?? Task.CompletedTask;

    /// <summary>The table copied from the menu, to paste in the same session.</summary>
    public MetadataNodeViewModel? CopiedTable { get; set; }

    /// <summary>Whether the copied table can be pasted where <paramref name="node"/> is: only inside the same session.</summary>
    public bool CanPasteOn(MetadataNodeViewModel node) =>
        node is not null && CopiedTable is { } copied && ReferenceEquals(copied.Owner, node.Owner) && node.Owner is { IsReadOnly: false };

    /// <summary>The window of the paste, or <c>null</c> when the copied table cannot be read.</summary>
    public async Task<PasteTableViewModel?> PreparePasteAsync() =>
        CopiedTable is { Owner: { } owner } source ? await owner.PrepareCopyAsync(source) : null;

    /// <summary>Shows the SQL editor of the session that loaded the folder.</summary>
    public void OpenEditorOf(MetadataFolderViewModel folder)
    {
        if (folder?.Owner is { } owner)
        {
            _workspaces.Activate(owner);
        }
    }

    /// <summary>Shows the SQL editor of the session of the schemas.</summary>
    public void OpenEditorOf(SchemasFolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _workspaces.Activate(folder.Session);
    }

    /// <summary>The open session of the selected connection or object, if any.</summary>
    public SessionWorkspaceViewModel? SelectedSession => SelectedItem switch
    {
        SessionNodeViewModel node => node.Workspace,
        MetadataNodeViewModel node => node.Owner,
        SchemasFolderViewModel folder => folder.Session,
        _ => null,
    };

    /// <summary>Shows the editor of the session that loaded the object.</summary>
    public SessionWorkspaceViewModel? ActivateOwner(MetadataNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Owner is { } owner)
        {
            _workspaces.Activate(owner);
        }

        return node.Owner;
    }

    /// <summary>Opens the tree down to an object found by the search and selects it; false when it is not there.</summary>
    public async Task<bool> RevealAsync(SessionWorkspaceViewModel workspace, FoundObject found)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(found);
        return await workspace.FindNodePathAsync(found) is { } path && Reveal(workspace, path);
    }

    /// <summary>Expands the tree down to the last node of the path and selects it.</summary>
    internal bool Reveal(SessionWorkspaceViewModel workspace, IReadOnlyList<MetadataNodeViewModel> path)
    {
        var line = Node(workspace.Profile.Id);
        var session = line?.SessionLine(workspace);
        if (line is null || session is null)
        {
            return false;
        }

        line.IsExpanded = true;
        session.IsExpanded = true;
        var parents = session.Children;
        for (var i = 0; i < path.Count; i++)
        {
            var next = path[i];
            var siblings = i == 0 ? parents : path[i - 1].DisplayChildren;
            foreach (var folder in siblings.OfType<MetadataFolderViewModel>().Where(f => f.Items.Contains(next)))
            {
                folder.IsExpanded = true;
            }

            if (i < path.Count - 1)
            {
                next.IsExpanded = true;
            }
        }

        SelectedItem = path[^1];
        return true;
    }

    partial void OnSelectedItemChanged(ViewModelBase? value)
    {
        if (value is MetadataNodeViewModel { IsPlaceholder: false, Owner: { } owner } node)
        {
            owner.SelectedNode = node;
        }
    }

    partial void OnFilterChanged(string value) => Rebuild();

    // The line of the session that opened or closed: the connection's, or that of one of its other databases.
    private void Follow(SessionWorkspaceViewModel workspace)
    {
        var id = workspace.Profile.Id;
        if (workspace.OpenedDatabase is { } database)
        {
            Node(id)?.FollowDatabase(database, _workspaces.FirstOf(id, database));
        }
        else
        {
            Node(id)?.Attach(_workspaces.FirstOf(id));
        }
    }

    /// <summary>Opens the session of another database of the server (ADR-MDA-072); the text of the failure, if it failed.</summary>
    internal async Task<string?> OpenDatabaseAsync(SessionWorkspaceViewModel connection, string database)
    {
        var opened = await _connections.OpenDatabaseAsync(connection.Profile.Id, database);
        return opened.IsFailure ? Messages.Translate(opened.Error!.Message) : null;
    }

    /// <summary>The open session of a database, if any.</summary>
    internal SessionWorkspaceViewModel? SessionOf(Guid connectionId, string database) => _workspaces.FirstOf(connectionId, database);

    private ConnectionNodeViewModel? Node(Guid id) => _nodes.GetValueOrDefault(id);

    /// <summary>Every saved connection.</summary>
    internal IEnumerable<ConnectionItemViewModel> Profiles => _nodes.Values.Select(n => n.Item);

    /// <summary>The session of a database of a connection, opening it when needed; an empty name is the one of the profile.</summary>
    internal async Task<SessionWorkspaceViewModel?> EnsureSessionAsync(ConnectionNodeViewModel node, string database)
    {
        if (await EnsureSessionAsync(node) is null || database.Length == 0)
        {
            return node.Workspace;
        }

        if (_workspaces.FirstOf(node.Item.Id, database) is { } open)
        {
            return open;
        }

        node.IsExpanded = true;
        await node.OpenDatabaseAsync(database);
        return _workspaces.FirstOf(node.Item.Id, database);
    }

    /// <summary>The node of a connection, or null when it no longer exists.</summary>
    internal ConnectionNodeViewModel? NodeOf(Guid id) => Node(id);

    private void OnConnectionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        foreach (var group in Items.OfType<ConnectionFolderViewModel>())
        {
            _closedGroups[group.Name] = !group.IsExpanded;
        }

        var filter = Filter.Trim();
        var shown = new List<ConnectionNodeViewModel>();
        foreach (var item in _connections.Connections)
        {
            if (!_nodes.TryGetValue(item.Id, out var node))
            {
                _nodes[item.Id] = node = new ConnectionNodeViewModel(this, item);
                node.Attach(_workspaces.FirstOf(item.Id));
            }

            node.Item = item;
            var named = filter.Length == 0 || item.Matches(filter);
            if (node.Workspace is { } workspace)
            {
                workspace.ObjectFilter = named ? string.Empty : filter;
            }

            if (node.Workspace is not null || (named && !_hidden.Contains(item.Id)))
            {
                shown.Add(node);
            }
        }

        var total = _connections.Connections.Count;
        var listed = shown.Count(n => n.Workspace is not null || n.Item.Group is not { Length: > 0 } g || !_hiddenGroups.Contains(g));
        FilterNote = listed < total ? Strings.Format(Strings.FilteredCount, listed, total) : null;

        Items.Clear();
        foreach (var group in AllGroups().Order(StringComparer.CurrentCultureIgnoreCase))
        {
            var items = shown.Where(n => Same(n.Item.Group, group)).ToArray();
            if ((items.Length == 0 && filter.Length > 0) || (_hiddenGroups.Contains(group) && !items.Any(n => n.Workspace is not null)))
            {
                continue;
            }

            var members = MembersOf(group);
            Items.Add(new ConnectionFolderViewModel(group, items, members.Count)
            {
                IsExpanded = !_closedGroups.GetValueOrDefault(group),
            });
        }

        foreach (var node in shown.Where(n => string.IsNullOrEmpty(n.Item.Group)))
        {
            Items.Add(node);
        }
    }
}

/// <summary>One connection of the filter window.</summary>
public sealed partial class ConnectionChoiceViewModel : ObservableObject
{
    /// <summary>Creates the line.</summary>
    public ConnectionChoiceViewModel(Guid id, string name, bool isShown)
    {
        Id = id;
        Name = name;
        _isShown = isShown;
    }

    /// <summary>The connection.</summary>
    public Guid Id { get; }

    /// <summary>Its name.</summary>
    public string Name { get; }

    /// <summary>Whether the panel shows it.</summary>
    [ObservableProperty]
    private bool _isShown;
}

/// <summary>A group of connections in the tree.</summary>
public sealed partial class ConnectionFolderViewModel : ExplorerItemViewModel
{
    private readonly int _total;

    internal ConnectionFolderViewModel(string name, IReadOnlyList<ConnectionNodeViewModel> items, int total)
    {
        Name = name;
        Items = items;
        _total = total;
    }

    /// <summary>Group name.</summary>
    public string Name { get; }

    /// <summary>Its connections that show.</summary>
    public IReadOnlyList<ConnectionNodeViewModel> Items { get; }

    /// <summary>Whether it has no connection at all, so it may be deleted.</summary>
    public bool CanDelete => _total == 0;

    /// <summary>Whether the group shows fewer connections than it has.</summary>
    public bool IsFiltered => Items.Count < _total;

    /// <summary>"1 of 2" while filtered.</summary>
    public string? FilterNote => IsFiltered ? Strings.Format(Strings.FilteredCount, Items.Count, _total) : null;

    /// <summary>Whether a connection being dragged would be dropped here.</summary>
    [ObservableProperty]
    private bool _isDropTarget;
}

/// <summary>A line of the panel with a session of its own: its objects show under it.</summary>
public abstract partial class SessionNodeViewModel : ExplorerItemViewModel
{
    private readonly ExplorerLeafViewModel _waiting = new(Strings.WorkspaceLoading, "Database");
    private MetadataNodeViewModel? _onlySchema;
    private SchemasFolderViewModel? _schemas;

    // Which folders of the root are open: a refresh builds them again.
    private readonly Dictionary<string, bool> _rootFolders = [];

    private protected SessionNodeViewModel(ConnectionTreeViewModel tree)
    {
        Tree = tree;
        Children.Add(_waiting);
    }

    private protected ConnectionTreeViewModel Tree { get; }

    /// <summary>Name shown on the line.</summary>
    public abstract string Name { get; }

    /// <summary>The open session, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    private SessionWorkspaceViewModel? _workspace;

    /// <summary>Whether there is an open session.</summary>
    public bool IsConnected => Workspace is not null;

    /// <summary>The objects of the session.</summary>
    public ObservableCollection<ViewModelBase> Children { get; } = [];

    /// <summary>Task of the last connection or load, observable by tests.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    // Expanding a closed connection connects it.
    private protected override void OnExpandedChanged(bool expanded)
    {
        if (expanded && Workspace is null)
        {
            Loading = ConnectAsync();
        }
        else if (expanded && Workspace?.RootsError is not null)
        {
            // Opening it again reads again.
            Loading = Workspace.RefreshObjectsAsync();
        }
        else if (expanded && _onlySchema is not null)
        {
            Loading = _onlySchema.EnsureLoadedAsync();
        }
        else if (expanded)
        {
            ExpandSingleSchema();
        }
    }

    internal void Attach(SessionWorkspaceViewModel? workspace)
    {
        if (ReferenceEquals(workspace, Workspace))
        {
            return;
        }

        if (Workspace is { } old)
        {
            old.Objects.CollectionChanged -= OnObjectsChanged;
            old.RootsChanged -= OnRootsChanged;
            old.FilterApplied -= OnFilterApplied;
        }

        ForgetSchema();
        _schemas = null;
        _rootFolders.Clear();
        ForgetExtras();
        Workspace = workspace;
        Children.Clear();
        if (workspace is null)
        {
            IsExpanded = false;
            Children.Add(_waiting);
            return;
        }

        workspace.Objects.CollectionChanged += OnObjectsChanged;
        workspace.RootsChanged += OnRootsChanged;
        workspace.FilterApplied += OnFilterApplied;
        ShowObjects();
        Loading = workspace.OnNavigatedToAsync();
    }

    /// <summary>Opens the session of this line; the text of the failure, if it could not.</summary>
    internal abstract Task<string?> OpenSessionAsync();

    /// <summary>Opens the session of this line; when it fails, a line under it says why.</summary>
    public async Task ConnectAsync()
    {
        var failure = await OpenSessionAsync();
        if (Workspace is null)
        {
            // It failed: the line under this one says why.
            Children.Clear();
            Children.Add(new ExplorerLeafViewModel(failure ?? string.Empty, "Close"));
        }
    }

    private protected abstract void ForgetExtras();

    private protected abstract void AddExtras();

    private void OnObjectsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Workspace is not { IsReplacingRoots: true })
        {
            ShowObjects();
        }
    }

    private void OnRootsChanged(object? sender, EventArgs e)
    {
        ShowObjects();
        if (IsExpanded)
        {
            ExpandSingleSchema();
        }
    }

    private void OnFilterApplied(object? sender, EventArgs e)
    {
        var filtering = Workspace?.ObjectFilter.Trim().Length > 0;
        foreach (var folder in Children.OfType<MetadataFolderViewModel>())
        {
            folder.ApplyVisibility(filtering);
        }

        _schemas?.ApplyVisibility(filtering);
    }

    // A database with one schema opens it together with the connection, the first time it shows.
    private void ExpandSingleSchema()
    {
        if (Workspace is { RootsLoaded: true, Layout.HasSchemas: true } workspace
            && workspace.Objects is [{ Object.Kind: Domain.Databases.DatabaseObjectKind.Schema, HasLoaded: false } only])
        {
            only.IsExpanded = true;
            Loading = only.Loading;
        }
    }

    private void ShowObjects()
    {
        ForgetSchema();
        foreach (var folder in Children.OfType<MetadataFolderViewModel>().Where(f => f.Parent is null))
        {
            _rootFolders[folder.Name] = folder.IsExpanded;
        }

        Children.Clear();
        if (Workspace is not { } workspace)
        {
            return;
        }

        // A failed read is a line that says why, never a connection that looks empty.
        if (workspace.RootsError is { } error)
        {
            Children.Add(new ExplorerLeafViewModel(error, "Close"));
            AddExtras();
            return;
        }

        var layout = workspace.Layout;
        if (layout.HasSchemas && workspace.Objects.Count > 0 && workspace.Objects.All(n => n.Object.Kind == Domain.Databases.DatabaseObjectKind.Schema))
        {
            // Kept between refreshes, so it stays open or closed.
            _schemas ??= new SchemasFolderViewModel(workspace, null);
            _schemas.Show(workspace.Objects);
            Children.Add(_schemas);
            AddExtras();
            return;
        }

        // Without schemas, a database with a single one (SQLite) shows its folders directly.
        if (!layout.HasSchemas && workspace.Objects is [{ Object.Kind: Domain.Databases.DatabaseObjectKind.Schema } only])
        {
            _onlySchema = only;
            only.DisplayChildren.CollectionChanged += OnSchemaChanged;
            ShowSchema();

            // The schema is read when the user opens the connection in the tree, not when the session opens.
            if (IsExpanded)
            {
                Loading = only.EnsureLoadedAsync();
            }
            return;
        }

        // Objects at the root (Firebird) go in the same folders a schema would have.
        var atRoot = layout.Folders.Count > 0 && workspace.RootsLoaded && !workspace.Objects.Any(n =>
            n.Object.Kind is Domain.Databases.DatabaseObjectKind.Schema or Domain.Databases.DatabaseObjectKind.Catalog);
        IEnumerable<ViewModelBase> lines = atRoot
            ? MetadataNodeViewModel.GroupObjects(
                workspace.Objects, layout.Folders, null, workspace, _rootFolders, workspace.RootLazyFolders())
            : workspace.Objects;
        foreach (var line in lines)
        {
            Children.Add(line);
        }

        if (workspace.RootsTruncated)
        {
            Children.Add(new ExplorerLeafViewModel(Strings.Format(Strings.ExplorerTruncated, SessionWorkspaceViewModel.MetadataLimit), "Filter"));
        }

        AddExtras();
    }

    private void ShowSchema()
    {
        Children.Clear();
        foreach (var child in _onlySchema!.DisplayChildren)
        {
            Children.Add(child);
        }

        AddExtras();
    }

    private void OnSchemaChanged(object? sender, NotifyCollectionChangedEventArgs e) => ShowSchema();

    private void ForgetSchema()
    {
        if (_onlySchema is not null)
        {
            _onlySchema.DisplayChildren.CollectionChanged -= OnSchemaChanged;
            _onlySchema = null;
        }
    }
}

/// <summary>A connection in the tree.</summary>
public sealed partial class ConnectionNodeViewModel : SessionNodeViewModel
{
    internal ConnectionNodeViewModel(ConnectionTreeViewModel tree, ConnectionItemViewModel item)
        : base(tree) => _item = item;

    /// <summary>The saved connection.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    private ConnectionItemViewModel _item;

    /// <summary>Connection name.</summary>
    public override string Name => Item.Name;

    // It opens through the list of connections; the line under it says why it failed.
    internal override async Task<string?> OpenSessionAsync()
    {
        await Tree.ConnectAsync(this);
        return Item.Status ?? string.Empty;
    }

    /// <summary>The line of a session of this connection: its own, or that of one of its other databases.</summary>
    internal SessionNodeViewModel? SessionLine(SessionWorkspaceViewModel workspace) =>
        ReferenceEquals(Workspace, workspace)
            ? this
            : _catalogNodes?.Databases?.Items.OfType<DatabaseNodeViewModel>().FirstOrDefault(n => ReferenceEquals(n.Workspace, workspace));

    internal async Task OpenDatabaseAsync(string database)
    {
        if (_catalogNodes?.Databases is not { } folder)
        {
            return;
        }

        folder.IsExpanded = true;
        await folder.Loading;
        if (folder.Items.OfType<DatabaseNodeViewModel>().FirstOrDefault(n => n.Name == database) is { } found)
        {
            await found.ConnectAsync();
        }
    }

    internal void FollowDatabase(string database, SessionWorkspaceViewModel? workspace)
    {
        foreach (var node in _catalogNodes?.Databases?.Items.OfType<DatabaseNodeViewModel>().Where(n => n.Name == database) ?? [])
        {
            node.Attach(workspace);
        }
    }

    private SecurityFolderViewModel? _security;

    // Kept between refreshes, so the folders stay open and are not read again.
    private (SessionWorkspaceViewModel Workspace, CatalogFolderViewModel? Databases, IReadOnlyList<ExplorerItemViewModel> After)? _catalogNodes;

    private protected override void ForgetExtras()
    {
        _security = null;
        _catalogNodes?.Databases?.ReleaseDatabases();
        _catalogNodes = null;
    }

    // After the objects of the database, for the connectors that show users and roles.
    private protected override void AddExtras()
    {
        if (Workspace is { } workspace && Tree.CanReadAccess(workspace.Profile.ConnectorId))
        {
            if (_security?.Workspace != workspace)
            {
                _security = Tree.SecurityFolder(workspace);
            }

            Children.Add(_security);
        }

        if (Workspace is { } open)
        {
            if (_catalogNodes?.Workspace != open)
            {
                var (databases, after) = Tree.CatalogNodes(open);
                _catalogNodes = (open, databases, after);
            }

            if (_catalogNodes.Value.Databases is { } folder)
            {
                Children.Insert(0, folder);
            }

            foreach (var line in _catalogNodes.Value.After)
            {
                Children.Add(line);
            }
        }
    }
}

/// <summary>Another database of the server of an open connection (ADR-MDA-072): expanding it opens its own session.</summary>
public sealed class DatabaseNodeViewModel : SessionNodeViewModel
{
    private IReadOnlyList<ExplorerItemViewModel>? _folders;

    internal DatabaseNodeViewModel(ConnectionTreeViewModel tree, CatalogFolderViewModel folder, CatalogItem item)
        : base(tree)
    {
        Folder = folder;
        Properties = new CatalogItemViewModel(folder, item);
        Attach(tree.SessionOf(folder.Workspace.Profile.Id, item.Name));
    }

    /// <summary>The folder of the databases, in the session of the connection.</summary>
    public CatalogFolderViewModel Folder { get; }

    /// <summary>The entry of the catalog, for its properties window.</summary>
    public CatalogItemViewModel Properties { get; }

    /// <summary>Database name.</summary>
    public override string Name => Properties.Name;

    /// <summary>"disabled" for one that is off.</summary>
    public string StateText => Properties.StateText;

    internal override Task<string?> OpenSessionAsync() => Tree.OpenDatabaseAsync(Folder.Workspace, Name);

    private protected override void ForgetExtras() => _folders = null;

    private protected override void AddExtras()
    {
        if (Workspace is { } workspace)
        {
            foreach (var folder in _folders ??= Tree.DatabaseCatalogNodes(workspace))
            {
                Children.Add(folder);
            }
        }
    }
}
