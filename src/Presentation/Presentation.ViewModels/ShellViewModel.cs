using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Tasks;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Audit;
using MyDataAdministrator.Presentation.ViewModels.Compare;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.History;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Model;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;
using MyDataAdministrator.Presentation.ViewModels.Transfer;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels;

/// <summary>
/// Main window: menu, toolbars, the navigation panel, the tabs of the central area and the status bars. The current page is
/// always one of the open tabs; session workspaces open as tabs of their own.
/// </summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    /// <summary>Largest document whose caret line is computed on every refresh of the status bar.</summary>
    private const int MaxLineCountedLength = 2_000_000;

    private readonly ConnectionsViewModel _connections;
    private readonly List<PageViewModel> _back = [];
    private readonly List<PageViewModel> _forward = [];
    private bool _navigatingInHistory;
    private readonly AlertSignal _alertSignal;
    private readonly WorkspaceHost _workspaces;
    private SessionWorkspaceViewModel? _watched;
    private (IEditorDocument? Document, int Version, int Caret) _shownPlace;

    /// <summary>The permanent warning of a local database kept without encryption (ADR-MDA-053); null when there is none.</summary>
    public string? DatabaseNotice { get; }

    /// <summary>Whether there is a warning about the local database.</summary>
    public bool HasDatabaseNotice => DatabaseNotice is not null;

    /// <summary>The notice of a new version; null where the application does not look for one.</summary>
    public UpdatesViewModel? Updates { get; }

    /// <summary>Creates the shell with its pages, starting on the home page.</summary>
    public ShellViewModel(
        ConnectionsViewModel connections,
        QueryHistoryViewModel history,
        AuditViewModel audit,
        ModelViewModel model,
        CompareViewModel compare,
        TransferViewModel transfer,
        MonitorViewModel monitor,
        MetricsViewModel metrics,
        QueriesViewModel queries,
        AlertsViewModel alerts,
        BackupViewModel backup,
        AiViewModel ai,
        AlertSignal alertSignal,
        PreferencesViewModel preferences,
        ConnectViewModel connect,
        Search.SearchViewModel search,
        ShortcutMap shortcuts,
        AboutViewModel about,
        WorkspaceHost workspaces,
        DebugViewModel debug,
        Projects.ProjectPanelViewModel? project = null,
        Git.GitViewModel? git = null,
        GitHosting.GitHubViewModel? gitHub = null,
        IDatabaseProtectionStatus? databaseProtection = null,
        UpdatesViewModel? updates = null)
    {
        Updates = updates;
        DatabaseNotice = databaseProtection?.IsUnprotected == true ? Strings.DatabaseUnprotected : null;
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(preferences);
        _workspaces = workspaces;
        _alertSignal = alertSignal;
        Pages = new ReadOnlyCollection<PageViewModel>(
            [connections, history, audit, model, compare, transfer, monitor, metrics, queries, alerts, backup, ai, search, debug, preferences, connect, .. git is null ? [] : new PageViewModel[] { git }]);
        NavigationItems = [];
        About = about;
        Explorer = new ConnectionTreeViewModel(connections, workspaces);
        Shortcuts = shortcuts;
        ConnectPage = connect;
        HistoryPage = history;
        AuditPage = audit;
        ModelPage = model;
        ComparePage = compare;
        TransferPage = transfer;
        MonitorPage = monitor;
        MetricsPage = metrics;
        QueriesPage = queries;
        AlertsPage = alerts;
        BackupPage = backup;
        AiPage = ai;
        SearchPage = search;
        DebugPage = debug;

        OpenTabs = [];
        if (project is not null)
        {
            project.Explorer = Explorer;
            project.ShowPage = page => CurrentPage = page;
            project.ClosePage = page => CloseTabCommand.Execute(page);
            project.TextPages = () => OpenTabs.OfType<Projects.TextFileViewModel>();
            project.OpenDocuments = () => OpenTabs.OfType<Projects.TextFileViewModel>().Select(f => (f.Document, f.FilePath))
                .Concat(workspaces.Workspaces.SelectMany(w => w.Tabs).Where(t => t.FilePath is not null).Select(t => (t.Document, t.FilePath!)));
            Project = project;
        }

        if (project is not null && git is not null)
        {
            GitPage = git;
            git.Project = () => project.SelectedProject;
            git.Unsaved = UnsavedFilesOf;
            git.Reload = ReloadProjectAsync;
            git.Opened = cloned => project.ShowAsync(cloned);
            project.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(project.SelectedProject))
                {
                    _ = git.OnProjectChangedAsync();
                }
            };
            project.ShowChanges = async path =>
            {
                CurrentPage = git;
                await git.ShowChangesAsync(path);
            };
            project.ShowHistory = async path =>
            {
                CurrentPage = git;
                await git.ShowHistoryAsync(path);
            };
        }

        if (project is not null && gitHub is not null)
        {
            GitHubPage = gitHub;
            gitHub.Project = () => project.SelectedProject;
            gitHub.CloneFrom = address =>
            {
                if (GitPage is { } page)
                {
                    page.CloneAddress = address;
                    page.IsCloning = true;
                    CurrentPage = page;
                }
            };
        }

        Appearance = preferences;
        _currentPage = Empty;
        _connections = connections;

        search.Locate = Explorer.RevealAsync;
        workspaces.Opener = connections.OpenInBackgroundAsync;
        workspaces.Opened += (_, workspace) => NavigationItems.Add(workspace);
        workspaces.Activated += (_, workspace) => CurrentPage = workspace;
        workspaces.Closed += (_, workspace) =>
        {
            var wasCurrent = CurrentPage == workspace;
            OpenTabs.Remove(workspace);
            if (wasCurrent)
            {
                CurrentPage = LastTab();
            }

            NavigationItems.Remove(workspace);
            ForgetInHistory(workspace);
            foreach (var designer in OpenTabs.OfType<TableDesignerViewModel>().Where(d => d.Workspace == workspace).ToList())
            {
                CloseTabCommand.Execute(designer);
                ForgetInHistory(designer);
            }

            foreach (var principal in OpenTabs.OfType<PrincipalViewModel>().Where(p => p.Workspace == workspace).ToList())
            {
                CloseTabCommand.Execute(principal);
                ForgetInHistory(principal);
            }

            foreach (var page in Pages)
            {
                page.OnWorkspaceClosed(workspace);
            }
        };
    }

    /// <summary>Window title.</summary>
    public string Title => Strings.AppTitle;

    /// <summary>Pages available in the navigation list.</summary>
    public ReadOnlyCollection<PageViewModel> Pages { get; }

    /// <summary>The "Projeto" tab of the left panel; null only in tests that do not use projects.</summary>
    public Projects.ProjectPanelViewModel? Project { get; }

    /// <summary>The "save" shortcut and menu: the text file of a project or the tab of the session.</summary>
    public System.Windows.Input.ICommand? SaveDocumentCommand =>
        CurrentPage is Projects.TextFileViewModel file ? file.SaveCommand : CurrentWorkspace?.SaveCommand;

    /// <summary>A session whose manual transaction is open, if any.</summary>
    public SessionWorkspaceViewModel? WorkspaceWithTransaction => _workspaces.Workspaces.FirstOrDefault(w => w.HasOpenTransaction);

    /// <summary>The open transaction of the session shown, for the status bar.</summary>
    [ObservableProperty]
    private string _transactionNotice = string.Empty;

    /// <summary>Whether a text file of a project has changes that would be lost.</summary>
    public bool HasUnsavedTextFiles => OpenTabs.OfType<Projects.TextFileViewModel>().Any(f => f.IsDirty);

    /// <summary>What the About window shows.</summary>
    public AboutViewModel About { get; }

    /// <summary>The list of saved connections to manage or connect to (Banco de Dados, Conectar).</summary>
    public PageViewModel ConnectPage { get; }

    /// <summary>Query history (Ferramentas).</summary>
    public PageViewModel HistoryPage { get; }

    /// <summary>Audit trail (Ferramentas).</summary>
    public PageViewModel AuditPage { get; }

    /// <summary>Schema model (Ferramentas).</summary>
    public PageViewModel ModelPage { get; }

    /// <summary>Schema comparison (Ferramentas).</summary>
    public PageViewModel ComparePage { get; }

    /// <summary>Table transfer (Ferramentas).</summary>
    public PageViewModel TransferPage { get; }

    /// <summary>Server sessions (Banco de Dados).</summary>
    public PageViewModel MonitorPage { get; }

    /// <summary>Server metrics (Ferramentas).</summary>
    public PageViewModel MetricsPage { get; }

    /// <summary>Query analysis (Ferramentas).</summary>
    public PageViewModel QueriesPage { get; }

    /// <summary>Alerts (Ferramentas and the status-bar notice).</summary>
    public PageViewModel AlertsPage { get; }

    /// <summary>Backups (Ferramentas).</summary>
    public PageViewModel BackupPage { get; }

    /// <summary>AI providers (Ferramentas).</summary>
    public PageViewModel AiPage { get; }

    /// <summary>Search of the whole database (Ferramentas).</summary>
    public PageViewModel SearchPage { get; }

    /// <summary>The GitHub page; null only in tests that do not use projects.</summary>
    public GitHosting.GitHubViewModel? GitHubPage { get; }

    /// <summary>The Git page; null only in tests that do not use projects.</summary>
    public Git.GitViewModel? GitPage { get; }

    private static bool IsUnder(string root, string path) =>
        !Path.GetRelativePath(root, path).StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(Path.GetRelativePath(root, path));

    private int UnsavedFilesOf(Application.Contracts.Projects.ProjectDto project) =>
        OpenTabs.OfType<Projects.TextFileViewModel>().Count(f => f.IsDirty && IsUnder(project.RootPath, f.FilePath))
        + _workspaces.Workspaces.SelectMany(w => w.Tabs).Count(t => t.IsDirty && t.FilePath is { } path && IsUnder(project.RootPath, path));

    // Git changed the folder: the clean files that are open are read again, and then the tree.
    private async Task ReloadProjectAsync()
    {
        if (Project?.SelectedProject is not { } project)
        {
            return;
        }

        foreach (var file in OpenTabs.OfType<Projects.TextFileViewModel>().Where(f => !f.IsDirty && IsUnder(project.RootPath, f.FilePath)).ToArray())
        {
            await file.ReloadAsync();
        }

        foreach (var tab in _workspaces.Workspaces.SelectMany(w => w.Tabs)
                     .Where(t => !t.IsDirty && t.FilePath is { } path && IsUnder(project.RootPath, path)).ToArray())
        {
            await tab.ReloadAsync();
        }

        await Project.RefreshAsync();
    }

    /// <summary>Opens the Git page with the clone form.</summary>
    [RelayCommand]
    private void CloneRepository()
    {
        if (GitPage is { } git)
        {
            git.IsCloning = true;
            CurrentPage = git;
        }
    }

    /// <summary>Opens the Git page and runs one of its actions.</summary>
    [RelayCommand]
    private async Task RunGitAsync(string action)
    {
        if (GitPage is not { } git)
        {
            return;
        }

        CurrentPage = git;
        await LastNavigation;
        switch (action)
        {
            case "commit":
                git.TabIndex = 0;
                break;
            case "fetch":
                await git.FetchAsync();
                break;
            case "pull":
                await git.PullAsync();
                break;
            case "push":
                await git.PushAsync();
                break;
        }
    }

    /// <summary>The selected item of the navigation panel; null when the current page is not listed there.</summary>
    public PageViewModel? NavigationSelection
    {
        get => NavigationItems.Contains(CurrentPage) ? CurrentPage : null;
        set
        {
            // The list reports null when the current page is one that it does not list.
            if (value is not null)
            {
                CurrentPage = value;
            }
        }
    }

    /// <summary>The "Conexões" panel.</summary>
    public ConnectionTreeViewModel Explorer { get; }

    /// <summary>What the central area shows with no tab open.</summary>
    public EmptyViewModel Empty { get; } = new();

    /// <summary>Offset of the local time zone, for the status bar.</summary>
    public string TimeZoneText { get; } = "UTC" + DateTimeOffset.Now.ToString("zzz", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Language of the interface, for the status bar.</summary>
    public string LanguageText { get; } = System.Globalization.CultureInfo.CurrentUICulture.Name;

    /// <summary>Whether the current session writes, for the status bar.</summary>
    public string AccessText => CurrentWorkspace is not { } w ? string.Empty : w.IsReadOnly ? Strings.StatusReadOnly : Strings.StatusWritable;

    /// <summary>The selected tab: none while the central area is empty.</summary>
    public PageViewModel? SelectedTab
    {
        get => OpenTabs.Contains(CurrentPage) ? CurrentPage : null;
        set
        {
            // The tab strip reports "nothing selected", or a neighbour, when its selected tab goes away: the page is chosen here.
            if (value is not null && !_removingTab)
            {
                CurrentPage = value;
            }
        }
    }

    private bool _removingTab;

    private void RemoveTab(PageViewModel page)
    {
        _removingTab = true;
        try
        {
            OpenTabs.Remove(page);
        }
        finally
        {
            _removingTab = false;
        }

        OnPropertyChanged(nameof(SelectedTab));
    }

    private PageViewModel LastTab() => OpenTabs.Count == 0 ? Empty : OpenTabs[^1];

    /// <summary>The open session workspaces.</summary>
    public ObservableCollection<PageViewModel> NavigationItems { get; }

    /// <summary>The tabs of the central area: the pages the user opened and the open workspaces.</summary>
    public ObservableCollection<PageViewModel> OpenTabs { get; }

    /// <summary>The page of the connection form.</summary>
    public ConnectionsViewModel ConnectionsPage => _connections;

    /// <summary>Whether the session of the current workspace is running something (the session runs one operation at a time).</summary>
    public bool IsBusy => CurrentWorkspace?.IsBusy == true;

    /// <summary>The look of the window (Arquivo, Preferências); also the page of the same name.</summary>
    public PreferencesViewModel Appearance { get; }

    /// <summary>The page shown in the content area.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentWorkspace), nameof(CanGenerateData))]
    [NotifyPropertyChangedFor(nameof(HasWorkspace))]
    [NotifyPropertyChangedFor(nameof(ContextConnection))]
    [NotifyPropertyChangedFor(nameof(ContextEnvironment))]
    [NotifyPropertyChangedFor(nameof(HasEnvironment))]
    private PageViewModel _currentPage;

    /// <summary>Task of the last navigation, observable by tests.</summary>
    public Task LastNavigation { get; private set; } = Task.CompletedTask;

    /// <summary>The open session whose workspace is the current page, if any.</summary>
    public SessionWorkspaceViewModel? CurrentWorkspace => CurrentPage as SessionWorkspaceViewModel;

    /// <summary>Whether the current page is a session workspace (the SQL menu and the transaction buttons need one).</summary>
    public bool HasWorkspace => CurrentWorkspace is not null;

    /// <summary>Whether fictitious data can be written in the current connection: a relational one that is not read-only.</summary>
    public bool CanGenerateData => CurrentWorkspace is { IsReadOnly: false } w && Explorer.IsRelational(w.Profile.ConnectorId);

    /// <summary>Whether there is a page to go back to.</summary>
    public bool CanGoBack => _back.Count > 0;

    /// <summary>Whether there is a page to go forward to.</summary>
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>The connection of the current session, or the text that says there is none.</summary>
    public string ContextConnection => CurrentWorkspace is { } w ? Strings.Format(Strings.ContextActiveSession, w.Subtitle) : Strings.ContextNoSession;

    /// <summary>The environment of the current session (Local, Produção...), or empty.</summary>
    public string ContextEnvironment => CurrentWorkspace is { } w ? EnvironmentLabels.Label(w.Profile.Environment) : string.Empty;

    /// <summary>Whether the current session has an environment to show.</summary>
    public bool HasEnvironment => CurrentWorkspace is not null;

    /// <summary>Whether the current session is in production: the context bar shows it in the critical color.</summary>
    public bool IsProduction => CurrentWorkspace is { } w && EnvironmentLabels.IsProduction(w.Profile.Environment);

    /// <summary>Cursor position of the active editor, for the status bar.</summary>
    [ObservableProperty]
    private string _editorPosition = string.Empty;

    /// <summary>Size of the selection of the active editor, for the status bar.</summary>
    [ObservableProperty]
    private string _editorSelection = string.Empty;

    /// <summary>Encoding and line ending of the active tab, for the status bar.</summary>
    [ObservableProperty]
    private string _editorEncoding = string.Empty;

    /// <summary>SQL dialect of the active session, for the status bar.</summary>
    [ObservableProperty]
    private string _editorDialect = string.Empty;

    /// <summary>The text of the status bar when there is no editor: what the window is doing.</summary>
    public string StatusText => CurrentWorkspace is null ? Strings.StatusNoEditor : Strings.StatusReady;

    /// <summary>The status-bar notice about firing alerts; empty when none (ADR-MDA-045).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAlertNotice))]
    private string _alertNotice = string.Empty;

    /// <summary>Whether the notice is shown.</summary>
    public bool HasAlertNotice => AlertNotice.Length > 0;

    /// <summary>The keys of every function.</summary>
    public ShortcutMap Shortcuts { get; }

    /// <summary>Loads what the window needs when it opens: the saved preferences and the first page.</summary>
    public async Task InitializeAsync()
    {
        await Appearance.LoadAsync();
        await Shortcuts.LoadAsync();

        // Not awaited: a slow network never holds the window.
        _ = Updates?.CheckAtStartAsync();
        await _connections.OnNavigatedToAsync();
        if (Project is not null)
        {
            await Project.InitializeAsync();
        }

        LastNavigation = CurrentPage.OnNavigatedToAsync();
        await LastNavigation;

        // A transfer the last run did not finish may have left tables behind (ADR-MDA-073).
        await ((Transfer.TransferViewModel)TransferPage).Batch.LoadLeftoversAsync(notify: true);
    }

    /// <summary>Opens the transfer of several tables with a session as source.</summary>
    public async Task ShowBatchTransferAsync(SessionWorkspaceViewModel workspace, string? schema, string? table = null)
    {
        var page = (Transfer.TransferViewModel)TransferPage;
        CurrentPage = page;
        await LastNavigation;
        await page.ShowBatchAsync(workspace, schema, table);
    }

    /// <summary>The debugger of routines.</summary>
    public DebugViewModel DebugPage { get; }

    /// <summary>Opens the debugger on a routine.</summary>
    public async Task ShowDebugAsync(SessionWorkspaceViewModel workspace, string objectId)
    {
        CurrentPage = DebugPage;
        await LastNavigation;
        await DebugPage.ShowAsync(workspace, objectId);
    }

    /// <summary>Opens the search of the database with a session chosen.</summary>
    public async Task ShowSearchAsync(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var page = (Search.SearchViewModel)SearchPage;
        page.Connection = workspace;
        CurrentPage = page;
        await LastNavigation;
    }

    /// <summary>Shows a page, opening its tab when it is not open.</summary>
    [RelayCommand]
    private void Navigate(PageViewModel? page)
    {
        // Preferences are a window of their own, not a tab of the central area.
        if (page is not null && page == Appearance)
        {
            PreferencesRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (page is not null)
        {
            CurrentPage = page;
        }
    }

    /// <summary>The user asked for the preferences window.</summary>
    public event EventHandler? PreferencesRequested;

    /// <summary>Creates an empty database file of the connector and offers a connection to it.</summary>
    public IAsyncRelayCommand<string> NewDatabaseCommand => _connections.NewDatabaseCommand;

    /// <summary>Opens the form of a new connection.</summary>
    [RelayCommand]
    private void NewConnection()
    {
        if (_connections.NewConnectionCommand.CanExecute(null))
        {
            _connections.NewConnectionCommand.Execute(null);
        }
    }

    /// <summary>Edits the connection selected in the panel, or the one of the open session.</summary>
    [RelayCommand]
    private void EditConnection()
    {
        var item = (Explorer.SelectedItem as ConnectionNodeViewModel)?.Item
            ?? _connections.Connections.FirstOrDefault(c => c.Id == CurrentWorkspace?.Profile.Id);
        if (item?.EditCommand.CanExecute(null) == true)
        {
            item.EditCommand.Execute(null);
        }
    }

    /// <summary>A new SQL editor tab in the open session; with no session, the list of connections to open one.</summary>
    [RelayCommand]
    private void NewEditor()
    {
        var workspace = CurrentWorkspace ?? _workspaces.Workspaces.LastOrDefault();
        if (workspace is null)
        {
            CurrentPage = ConnectPage;
            return;
        }

        CurrentPage = workspace;
        workspace.NewTabCommand.Execute(null);
    }

    /// <summary>Records that the user clicked or typed in the current page.</summary>
    public void MarkPageUsed() => CurrentPage.WasUsed = true;

    /// <summary>Opens the "Projeto" tab of the left panel.</summary>
    [RelayCommand]
    private void ShowProject()
    {
        if (Project is not null)
        {
            Appearance.ShowNavigator = true;
            Project.IsShown = true;
        }
    }

    /// <summary>Asks for a new project in the left panel.</summary>
    [RelayCommand]
    private void NewProject()
    {
        ShowProject();
        Project?.NewProjectCommand.Execute(null);
    }

    /// <summary>Asks for a folder to open as a project.</summary>
    [RelayCommand]
    private void OpenProject()
    {
        ShowProject();
        Project?.OpenFolderCommand.Execute(null);
    }

    private IEditorDocument? CurrentDocument => CurrentPage switch
    {
        Projects.TextFileViewModel file => file.Document,
        SessionWorkspaceViewModel { HasTabs: true } workspace => workspace.Document,
        _ => null,
    };

    /// <summary>Marks or unmarks the line of the caret in a file of the project.</summary>
    [RelayCommand]
    private void ToggleBookmark()
    {
        if (CurrentDocument is { } document)
        {
            Project?.ToggleBookmark(document);
        }
    }

    /// <summary>Goes to the next marked line.</summary>
    [RelayCommand]
    private void NextBookmark()
    {
        if (CurrentDocument is { } document)
        {
            Projects.ProjectPanelViewModel.GoToBookmark(document, forward: true);
        }
    }

    /// <summary>Goes to the previous marked line.</summary>
    [RelayCommand]
    private void PreviousBookmark()
    {
        if (CurrentDocument is { } document)
        {
            Projects.ProjectPanelViewModel.GoToBookmark(document, forward: false);
        }
    }

    /// <summary>Adds the table selected in the panel, or in the current session, to the favorites.</summary>
    [RelayCommand]
    private async Task AddFavoriteAsync()
    {
        var node = Explorer.SelectedItem as MetadataNodeViewModel ?? CurrentWorkspace?.SelectedNode;
        if (Project is not null && node is not null)
        {
            await Project.AddFavoriteAsync(node);
        }
    }

    /// <summary>Goes back to the page shown before.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Step(_back, _forward);

    /// <summary>Goes forward again after going back.</summary>
    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void Forward() => Step(_forward, _back);

    /// <summary>Reloads the current page.</summary>
    [RelayCommand]
    private void Refresh() => LastNavigation = CurrentPage.OnNavigatedToAsync();

    /// <summary>Closes a tab; the tab of a session only hides it: the connection stays open until it is disconnected.</summary>
    [RelayCommand]
    private void CloseTab(PageViewModel? page)
    {
        if (page is null)
        {
            return;
        }

        if (page == Empty)
        {
            return;
        }

        if (page is Projects.TextFileViewModel { IsDirty: true, CloseAccepted: false } unsaved)
        {
            unsaved.IsAskingToClose = true;
            CurrentPage = unsaved;
            return;
        }

        var index = OpenTabs.IndexOf(page);
        RemoveTab(page);
        page.WasUsed = false;
        if (CurrentPage == page)
        {
            _navigatingInHistory = true;
            try
            {
                CurrentPage = OpenTabs.Count == 0 ? Empty : OpenTabs[Math.Clamp(index - 1, 0, OpenTabs.Count - 1)];
            }
            finally
            {
                _navigatingInHistory = false;
            }
        }

        ForgetInHistory(page);
    }

    /// <summary>Closes the session of the current workspace, if there is one.</summary>
    [RelayCommand(CanExecute = nameof(HasWorkspace))]
    private void Disconnect() => CurrentWorkspace?.CloseCommand.Execute(null);

    /// <summary>Opens the screen of a new table in the schema selected in the panel, or in the one of the current session.</summary>
    [RelayCommand]
    private async Task NewTableAsync()
    {
        var folder = Explorer.SelectedItem as MetadataFolderViewModel;
        var schema = folder?.TablesOf;
        var workspace = schema?.Owner ?? folder?.Session ?? CurrentWorkspace ?? _workspaces.Workspaces.LastOrDefault();
        schema ??= workspace?.Objects.FirstOrDefault(n => n.Object.Kind == DatabaseObjectKind.Schema);

        // A database without schemas (Firebird) lists its tables at the root.
        if (workspace is null || (schema is null && !workspace.Objects.Any(n => n.Object.Kind == DatabaseObjectKind.Table)
            && folder is not TablesFolderViewModel))
        {
            return;
        }

        var page = new TableDesignerViewModel(_connections.UseCases, _workspaces, workspace, schema);
        CurrentPage = page;
        await LastNavigation;
    }

    /// <summary>Shows the sessions and locks of a connection.</summary>
    public async Task ShowSessionsAsync(SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var page = (MonitorViewModel)MonitorPage;
        page.Connection = workspace;
        CurrentPage = page;
        await LastNavigation;
    }

    /// <summary>Opens a saved task: a script goes to a new tab of the editor, a backup path to the backup page. Nothing runs.</summary>
    public async Task OpenTaskAsync(SessionWorkspaceViewModel workspace, SavedTaskDto task)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(task);
        if (task.Kind == SavedTaskKind.Script)
        {
            workspace.OpenInNewTab(task.Content);
            CurrentPage = workspace;
        }
        else
        {
            var page = (BackupViewModel)BackupPage;
            page.Connection = workspace;
            page.Path = task.Content;
            CurrentPage = page;
        }

        await LastNavigation;
    }

    /// <summary>Shows the tab of a user or role, opening it when needed (ADR-MDA-069).</summary>
    public async Task ShowPrincipalAsync(PrincipalNodeViewModel node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var page = OpenTabs.OfType<PrincipalViewModel>()
            .FirstOrDefault(p => p.Workspace == node.Workspace && p.Name == node.Name && p.Scope == node.Principal.Scope);
        if (page is null)
        {
            page = new PrincipalViewModel(_connections.UseCases, node.Workspace, node.Name, node.Principal.Scope);
            page.Applied += (_, _) => _ = node.Folder.RefreshAsync();
        }

        CurrentPage = page;
        await LastNavigation;
    }

    /// <summary>Shows the tab that creates a user or a role.</summary>
    public async Task ShowNewPrincipalAsync(PrincipalFolderViewModel folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var page = PrincipalViewModel.New(_connections.UseCases, folder.Security.Workspace, folder.IsRoles);
        page.Applied += (_, _) => _ = folder.Security.RefreshAsync();
        CurrentPage = page;
        await LastNavigation;
    }

    /// <summary>
    /// Shows the screen that edits a table, on the tab given (the positions of <see cref="TableDesignerViewModel"/>);
    /// with <paramref name="create"/>, a new line is started there.
    /// </summary>
    public async Task<TableDesignerViewModel?> ShowTableEditorAsync(MetadataNodeViewModel table, int tab, bool create = false)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.Owner is not { } workspace || workspace.DesignTable(table) is not { } page)
        {
            return null;
        }

        page.SelectedTab = tab;
        CurrentPage = page;
        await LastNavigation;
        await page.Loading;
        if (create)
        {
            if (tab == TableDesignerViewModel.ColumnsTab)
            {
                page.ApplyColumn(page.DraftColumn(isNew: true), isNew: true);
            }
            else
            {
                page.AddItem();
            }
        }

        return page;
    }

    /// <summary>Opens the table screen on a column and selects it; <c>null</c> when the table is not found.</summary>
    public async Task<TableDesignerViewModel?> ShowColumnAsync(MetadataNodeViewModel column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.Owner?.SchemaOf(column) is not { } table
            || await ShowTableEditorAsync(table, TableDesignerViewModel.ColumnsTab) is not { } page)
        {
            return null;
        }

        page.SelectedColumn = page.Columns.FirstOrDefault(c => c.Name == column.Object.Name);
        return page.SelectedColumn is null ? null : page;
    }

    /// <summary>Shows the model of a session for one schema (all when <c>null</c>), with a table selected when given.</summary>
    public async Task ShowModelAsync(SessionWorkspaceViewModel workspace, string? schema, string? table = null)
    {
        var page = (ModelViewModel)ModelPage;
        CurrentPage = page;
        await LastNavigation;
        await page.ShowAsync(workspace, schema, table);
    }

    /// <summary>Opens the comparison and puts the session in its first empty side.</summary>
    public async Task ShowCompareAsync(SessionWorkspaceViewModel workspace)
    {
        var page = (CompareViewModel)ComparePage;
        CurrentPage = page;
        await LastNavigation;
        await page.OnNavigatedToAsync();
        page.Choose(workspace);
    }

    /// <summary>Opens the data tab of the comparison with a table as the source.</summary>
    public async Task ShowDataCompareAsync(SessionWorkspaceViewModel workspace, string? schema, string table)
    {
        var page = (CompareViewModel)ComparePage;
        CurrentPage = page;
        await LastNavigation;
        await page.OnNavigatedToAsync();
        await page.Data.ShowAsync(workspace, schema, table);
    }

    /// <summary>
    /// Recomputes what the status bar shows about the active editor: line and column of the caret, the size of the selection,
    /// encoding with line ending, and the dialect. Called by the window a few times a second.
    /// </summary>
    public void RefreshEditorStatus()
    {
        var firing = _alertSignal.Firing;
        var notice = firing > 0 ? Strings.Format(Strings.StatusAlerts, firing) : string.Empty;
        if (notice != AlertNotice)
        {
            AlertNotice = notice;
        }

        CurrentWorkspace?.TickTransaction();
        var pending = CurrentWorkspace?.TransactionNotice ?? string.Empty;
        if (pending != TransactionNotice)
        {
            TransactionNotice = pending;
        }

        if (CurrentWorkspace is not { HasTabs: true } workspace)
        {
            _shownPlace = default;
            EditorPosition = string.Empty;
            EditorSelection = string.Empty;
            EditorEncoding = string.Empty;
            EditorDialect = string.Empty;
            return;
        }

        var document = workspace.Document;
        var caret = Math.Clamp(document.CaretOffset, 0, document.Length);
        (IEditorDocument? Document, int Version, int Caret) place = (document, document.Version, caret);
        if (place == _shownPlace && EditorPosition.Length > 0)
        {
            // Nothing moved since the last tick.
        }
        else if (document.Length <= MaxLineCountedLength)
        {
            var (line, column) = document.PlaceOf(caret);
            EditorPosition = Strings.Format(Strings.StatusPosition, line, column);
        }
        else
        {
            EditorPosition = caret.ToString(System.Globalization.CultureInfo.CurrentCulture);
        }

        _shownPlace = place;
        var selection = document.Selection;
        EditorSelection = selection.IsEmpty ? string.Empty : Strings.Format(Strings.StatusSelected, selection.Length);
        var encoding = workspace.ActiveTab.Encoding;
        EditorEncoding = $"{EncodingName(encoding.Kind)} · {(encoding.NewLine == "\r\n" ? "CRLF" : "LF")}";
        EditorDialect = workspace.Profile.ConnectorId;
    }

    partial void OnCurrentPageChanged(PageViewModel? oldValue, PageViewModel newValue)
    {
        if (newValue != Empty && !OpenTabs.Contains(newValue))
        {
            OpenTabs.Add(newValue);
        }

        // Backup looks at the database the user was working in, not at the one it showed the last time.
        if (newValue == BackupPage && oldValue is SessionWorkspaceViewModel used)
        {
            ((BackupViewModel)BackupPage).Follow(used);
        }

        if (!_navigatingInHistory)
        {
            if (oldValue is not null && oldValue != newValue && OpenTabs.Contains(oldValue))
            {
                _back.Add(oldValue);
            }

            _forward.Clear();
        }

        // A page the user only looked at closes when another one opens. The history still leads back to it.
        if (oldValue is not null && oldValue != newValue && oldValue is not SessionWorkspaceViewModel && !oldValue.WasUsed)
        {
            RemoveTab(oldValue);
        }

        RaiseHistoryChanged();
        Project?.TrackOpenDocuments();
        OnPropertyChanged(nameof(NavigationSelection));
        OnPropertyChanged(nameof(SelectedTab));
        OnPropertyChanged(nameof(AccessText));
        OnPropertyChanged(nameof(SaveDocumentCommand));
        Watch(newValue as SessionWorkspaceViewModel);
        OnPropertyChanged(nameof(IsProduction));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(StatusText));
        DisconnectCommand.NotifyCanExecuteChanged();
        RefreshEditorStatus();
        LastNavigation = newValue.OnNavigatedToAsync();
    }

    private void Watch(SessionWorkspaceViewModel? workspace)
    {
        if (ReferenceEquals(_watched, workspace))
        {
            return;
        }

        if (_watched is not null)
        {
            _watched.PropertyChanged -= OnWorkspaceChanged;
        }

        _watched = workspace;
        if (_watched is not null)
        {
            _watched.PropertyChanged += OnWorkspaceChanged;
        }
    }

    private void OnWorkspaceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionWorkspaceViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    private void Step(List<PageViewModel> from, List<PageViewModel> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        var target = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(CurrentPage);
        _navigatingInHistory = true;
        try
        {
            CurrentPage = target;
        }
        finally
        {
            _navigatingInHistory = false;
        }

        RaiseHistoryChanged();
    }

    // A page may be in the history many times, and leaving it adds it once more: called after the current page changed.
    private void ForgetInHistory(PageViewModel page)
    {
        _back.RemoveAll(p => p == page);
        _forward.RemoveAll(p => p == page);
        RaiseHistoryChanged();
    }

    private void RaiseHistoryChanged()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        BackCommand.NotifyCanExecuteChanged();
        ForwardCommand.NotifyCanExecuteChanged();
    }

    private static string EncodingName(ScriptEncodingKind kind) => kind switch
    {
        ScriptEncodingKind.Utf8Bom => "UTF-8 BOM",
        ScriptEncodingKind.Latin1 => "Latin-1",
        _ => "UTF-8",
    };
}
