using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Sql;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Admin;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Editor;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Domain.Databases;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Assistant;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// One open session: object explorer, SQL document and results (EFT stage 1 vertical flow). The SQL
/// text is an <see cref="IEditorDocument"/>, so this view model does not know the editor component
/// (ADR-MDA-001).
/// </summary>
public sealed partial class SessionWorkspaceViewModel : PageViewModel, IEditorCompletionSource, IAiEditorContext
{
    /// <summary>Most objects of one container the explorer shows; one more is asked for, to know there are others.</summary>
    internal const int MetadataLimit = 10_000;

    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _host;
    private readonly IStatementSplitter _splitter;
    private readonly ISqlDialectRegistry _dialects;
    private readonly ISqlCompletionService _completion;
    private readonly ISimpleSelectAnalyzer _simpleSelect;
    private readonly ISqlLineBreaker _lineBreaker;
    private readonly ISqlFormatter _formatter;
    private readonly Snippets.SnippetLibrary? _snippets;
    private Task? _metadataLoad;
    private readonly IEditorDocumentFactory _documents;
    private readonly IScriptFileService _files;
    private int _untitledCount;
    private bool _draftsReady;
    private CancellationTokenSource? _draftTimer;
    private readonly SemaphoreSlim _draftGate = new(1, 1);

    /// <summary>Creates the workspace of an open session.</summary>
    public SessionWorkspaceViewModel(
        IUseCaseRunner useCases,
        WorkspaceHost host,
        SessionDescriptor session,
        ConnectionProfileDto profile,
        IEditorDocumentFactory documents,
        IScriptFileService files,
        IStatementSplitter splitter,
        ISqlDialectRegistry dialects,
        ISqlCompletionService completion,
        ISimpleSelectAnalyzer simpleSelect,
        ISqlLineBreaker lineBreaker,
        ISqlFormatter formatter,
        Snippets.SnippetLibrary? snippets = null,
        ISqlParameterService? parameters = null)
    {
        _snippets = snippets;
        Parameters = parameters;
        _lineBreaker = lineBreaker;
        _formatter = formatter;
        _simpleSelect = simpleSelect;
        _completion = completion;
        _splitter = splitter;
        _dialects = dialects;
        _useCases = useCases;
        _host = host;
        Session = session;
        Profile = profile;
        _documents = documents;
        _files = files;
        Assistant = new AiAssistantViewModel(useCases, this);
        _activeTab = AddTab();
        Tabs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTabs));
    }

    /// <summary>The AI panel of this session; its history dies with the session.</summary>
    public AiAssistantViewModel Assistant { get; }

    string IAiEditorContext.ConnectorId => Profile.ConnectorId;

    Guid IAiEditorContext.SessionId => Session.SessionId.Value;

    string IAiEditorContext.CurrentSql() =>
        Document.Selection is { IsEmpty: false } selection ? Document.GetText(selection.Start, selection.Length) : Document.GetText();

    string? IAiEditorContext.SelectedObjectName() => SelectedNode is { IsPlaceholder: false } node ? node.Object.Name : null;

    bool IAiEditorContext.Insert(string sql)
    {
        // Text only: nothing runs, and a running tab is not touched.
        if (IsBusy)
        {
            return false;
        }

        EnsureTab();

        var separator = Document.Length == 0 ? string.Empty : Environment.NewLine + Environment.NewLine;
        Document.Replace(Document.Length, 0, separator + sql);
        return true;
    }

    /// <summary>The editor tabs; empty after the user closes the last one.</summary>
    public ObservableCollection<SqlEditorTabViewModel> Tabs { get; } = [];

    private SqlEditorTabViewModel _activeTab = null!;

    /// <summary>
    /// The tab being edited. With no tab open it is a spare one that is not listed, so status messages still have where to go.
    /// </summary>
    public SqlEditorTabViewModel ActiveTab
    {
        get => _activeTab;
        set
        {
            // The list of tabs sets null while the selected one is being removed.
            if (value is not null && SetProperty(ref _activeTab, value))
            {
                OnActiveTabReplaced();
            }
        }
    }

    /// <summary>Whether an editor tab is open.</summary>
    public bool HasTabs => Tabs.Count > 0;

    // What is about to be shown in the editor area needs a listed tab.
    private void EnsureTab()
    {
        if (!Tabs.Contains(ActiveTab))
        {
            AddTab();
        }
    }

    /// <summary>Whether a statement runs in any tab: the session runs one operation at a time.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The tab waiting for the answer to "save before closing?", if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingClose))]
    [NotifyPropertyChangedFor(nameof(PendingCloseText))]
    private SqlEditorTabViewModel? _pendingClose;

    /// <summary>The text of the active tab.</summary>
    public IEditorDocument Document => ActiveTab.Document;

    /// <inheritdoc />
    public override string? IconConnectorId => Profile.ConnectorId;

    /// <summary>Result sets of the active tab.</summary>
    public ObservableCollection<ResultGridViewModel> Results => ActiveTab.Results;

    /// <summary>Selected result set of the active tab.</summary>
    public ResultGridViewModel? SelectedResult => ActiveTab.SelectedResult;

    /// <summary>Status of the active tab.</summary>
    public string? Status => ActiveTab.Status;

    /// <summary>Whether the status of the active tab is an error.</summary>
    public bool StatusIsError => ActiveTab.StatusIsError;

    /// <summary>Whether the active tab is running.</summary>
    public bool IsRunning => ActiveTab.IsRunning;

    /// <summary>Run (or cancel) in the active tab.</summary>
    public IAsyncRelayCommand<bool?> ExecuteCommand => ActiveTab.ExecuteCommand;

    /// <summary>Shows the estimated plan of the statement of the active tab.</summary>
    public IAsyncRelayCommand ExplainCommand => ActiveTab.ExplainCommand;

    /// <summary>Cancels the run of the active tab.</summary>
    public ICommand ExecuteCancelCommand => ActiveTab.ExecuteCancelCommand;

    /// <summary>Whether a tab asks to save before closing.</summary>
    public bool HasPendingClose => PendingClose is not null;

    /// <summary>The question about the unsaved tab.</summary>
    public string PendingCloseText => PendingClose is { } tab ? Strings.Format(Strings.TabSavePrompt, tab.Name) : string.Empty;

    internal IUseCaseRunner UseCases => _useCases;

    /// <summary>Script and export file dialogs.</summary>
    internal IScriptFileService Files => _files;

    internal IStatementSplitter Splitter => _splitter;

    internal string DialectId => _dialects.Resolve(DialectKey).Id;

    // The generic connector takes the dialect chosen in the profile (ADR-MDA-090).
    private string DialectKey => Profile.ConnectorId == "odbc"
        && Profile.ProviderOptions?.FirstOrDefault(o => string.Equals(o.Key, "sql_dialect", StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } chosen
        ? chosen
        : Profile.ConnectorId;

    internal ISqlParameterService? Parameters { get; }

    /// <summary>Asks the user for the values of a script; the view sets it. False means do not run.</summary>
    public Func<ScriptValuesViewModel, Task<bool>>? AskValues { get; set; }

    internal PlanShelf PlanShelf => _host.PlanShelf(Profile.Id);

    internal Dictionary<string, ScriptValue> RememberedValues => _host.ScriptValues(Profile.Id);

    /// <summary>Longest line the "break lines" action aims for.</summary>
    internal const int LineBreakTarget = 2000;

    internal SqlLineBreakResult BreakLongLines(string text) => _lineBreaker.Break(DialectId, text, LineBreakTarget);

    private void OnActiveTabReplaced()
    {
        foreach (var name in new[] { nameof(Document), nameof(Results), nameof(SelectedResult), nameof(Status), nameof(StatusIsError), nameof(IsRunning), nameof(ExecuteCommand), nameof(ExecuteCancelCommand), nameof(ExplainCommand) })
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>Adds a tab and returns it; <paramref name="text"/> makes it a changed, unsaved tab (e.g. from the history).</summary>
    internal SqlEditorTabViewModel AddTab(string? text = null, string? name = null, Guid? id = null)
    {
        var untitled = name ?? Strings.Format(Strings.EditorUntitled, ++_untitledCount);
        var tab = new SqlEditorTabViewModel(this, _documents.Create(), untitled);
        if (id is { } known)
        {
            tab.Id = known;
        }

        Tabs.Add(tab);
        if (!string.IsNullOrEmpty(text))
        {
            tab.Document.SetText(text);
        }

        ActiveTab = tab;
        ScheduleDraftSave();
        return tab;
    }

    /// <summary>How long after the last change the tabs are saved (RF-MDA-025).</summary>
    public TimeSpan DraftSaveDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Brings back the tabs saved for this connection; a tab linked to a file is read again from disk.</summary>
    public async Task RestoreDraftsAsync()
    {
        var listed = await _useCases.RunAsync<IEditorDraftUseCases, Result<IReadOnlyList<EditorDraftDto>>>(
            uc => uc.ListAsync(Profile.Id, OpenedDatabase, CancellationToken.None));
        if (listed.IsSuccess && listed.Value.Count > 0)
        {
            var initial = ActiveTab;
            foreach (var draft in listed.Value)
            {
                await RestoreAsync(draft);
            }

            // The empty tab every workspace starts with only stays when nothing could be restored.
            if (Tabs.Count > 1 && initial.IsPristine)
            {
                Tabs.Remove(initial);
            }

            ActiveTab = Tabs[0];
        }

        _draftsReady = true;
    }

    private async Task RestoreAsync(EditorDraftDto draft)
    {
        if (draft.FilePath is { } path)
        {
            var read = await _files.ReadAsync(path, CancellationToken.None);
            if (read.IsFailure)
            {
                return; // The file is gone or unreadable: the tab is dropped, nothing is invented.
            }

            var tab = AddTab(id: draft.Id, name: draft.Title);
            tab.Load(read.Value);
        }
        else if (draft.SqlText is { Length: > 0 } text)
        {
            var tab = AddTab(id: draft.Id, name: draft.Title);
            tab.Document.SetText(text);
        }
    }

    /// <summary>Asks for a save of the tabs a moment after the last change; each change restarts the wait.</summary>
    internal void ScheduleDraftSave()
    {
        if (!_draftsReady)
        {
            return;
        }

        _draftTimer?.Cancel();
        _draftTimer?.Dispose();
        var timer = _draftTimer = new CancellationTokenSource();
        _ = SaveAfterDelayAsync(timer.Token);
    }

    private async Task SaveAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(DraftSaveDelay, token);
            await SaveDraftsAsync(cancellationToken: token);
        }
        catch (OperationCanceledException)
        {
            // A newer change took over.
        }
    }

    /// <summary>Saves the tabs now, without waiting for the delay.</summary>
    public async Task FlushDraftsAsync()
    {
        if (!_draftsReady)
        {
            return;
        }

        _draftTimer?.Cancel();
        await SaveDraftsAsync();
    }

    // One save at a time, and the tabs are read in its turn: an older set never overwrites a newer one.
    private async Task SaveDraftsAsync(bool onlyUnchanged = false, CancellationToken cancellationToken = default)
    {
        await _draftGate.WaitAsync(cancellationToken);
        try
        {
            await SaveDraftsCoreAsync(onlyUnchanged);
        }
        finally
        {
            _draftGate.Release();
        }
    }

    private async Task SaveDraftsCoreAsync(bool onlyUnchanged)
    {
        var tabs = Tabs
            .Where(t => !onlyUnchanged || !t.IsDirty)
            .Select(t => new EditorDraftDto(
                t.Id,
                t.Name,
                t.FilePath,
                t.FilePath is null && t.Document.Length <= EditorDraftDto.MaxTextLength ? t.Document.GetText() : null,
                t.Document.CaretOffset))
            .ToArray();
        // A failure to keep a draft never interrupts the user: the text is still in the editor.
        _ = await _useCases.RunAsync<IEditorDraftUseCases, Result<Unit>>(
            uc => uc.SaveAsync(Profile.Id, OpenedDatabase, Profile.ConnectorId, tabs, CancellationToken.None));
    }

    /// <summary>Tells the tabs that a run started or ended, so Run is enabled only where it can run.</summary>
    internal void OnTabRunningChanged()
    {
        IsBusy = Tabs.Any(t => t.IsRunning);
        foreach (var tab in Tabs)
        {
            tab.RefreshCanExecute();
        }
    }

    /// <summary>The open session.</summary>
    public SessionDescriptor Session { get; }

    /// <summary>The connection profile.</summary>
    public ConnectionProfileDto Profile { get; }

    /// <inheritdoc />
    public override string Title => _ordinal is { } n ? $"{BaseTitle} ({n})" : BaseTitle;

    /// <summary>The database opened besides the connection's own; null for the connection's own (ADR-MDA-072).</summary>
    public string? OpenedDatabase { get; init; }

    // Never a doubt about which database a command reaches.
    private string BaseTitle => OpenedDatabase is { } database ? $"{Profile.Name} · {database}" : Profile.Name;

    private int? _ordinal;

    /// <summary>Numbers the session when the same connection has more than one open (<c>null</c> when it is the only one).</summary>
    internal void SetOrdinal(int? ordinal)
    {
        if (_ordinal != ordinal)
        {
            _ordinal = ordinal;
            OnPropertyChanged(nameof(Title));
        }
    }

    /// <summary>Server identity, version and environment.</summary>
    public string Subtitle => $"{Profile.ConnectorId} · {Session.ServerIdentity} {Session.ServerVersion} · {Profile.Environment}";

    /// <summary>Whether the connection is read-only.</summary>
    public bool IsReadOnly => Profile.ReadOnly;

    /// <summary>Top-level objects (schemas, catalogs...).</summary>
    public ObservableCollection<MetadataNodeViewModel> Objects { get; } = [];

    /// <summary>Object selected in the explorer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(OpenDataCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateSchemaCommand), nameof(DropSchemaCommand), nameof(DropViewCommand))]
    [NotifyCanExecuteChangedFor(nameof(DropObjectCommand), nameof(RefreshViewCommand), nameof(EditDefinitionCommand))]
    [NotifyCanExecuteChangedFor(nameof(AlterSequenceCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(TruncateTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(VacuumTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(DropTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIndexCommand))]
    [NotifyCanExecuteChangedFor(nameof(DropIndexCommand))]
    private MetadataNodeViewModel? _selectedNode;

    /// <summary>Text that filters the loaded objects of the explorer.</summary>
    [ObservableProperty]
    private string _objectFilter = string.Empty;

    /// <summary>Metadata load error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMetadataError))]
    private string? _metadataError;

    /// <summary>Whether <see cref="MetadataError"/> is set.</summary>
    public bool HasMetadataError => MetadataError is not null;

    /// <summary>Whether an object is selected.</summary>
    public bool HasSelection => SelectedNode is { IsPlaceholder: false };

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label.</summary>
    public string SqlHintText => Strings.WorkspaceSqlHint;

    /// <summary>Label.</summary>
    public string ExecuteText => Strings.WorkspaceExecute;

    /// <summary>Tooltip of the explain button.</summary>
    public string ExplainPlanTip => Strings.ExplainPlanTip;

    /// <summary>Label.</summary>
    public string OpenFileText => Strings.TabOpenFile;

    /// <summary>Label.</summary>
    public string SaveText => Strings.TabSave;

    /// <summary>Label.</summary>
    public string SaveAsText => Strings.TabSaveAs;

    /// <summary>Label.</summary>
    public string NewTabText => Strings.TabNew;

    /// <summary>Label.</summary>
    public string CloseTabText => Strings.TabClose;

    /// <summary>Label.</summary>
    public string DiscardText => Strings.TabDiscard;

    /// <summary>Label.</summary>
    public string KeepOpenText => Strings.TabKeepOpen;

    /// <summary>Label.</summary>
    public string CancelText => Strings.WorkspaceCancel;

    /// <summary>Label.</summary>
    public string CloseText => Strings.WorkspaceClose;

    /// <summary>Label.</summary>
    public string ReadOnlyText => Strings.WorkspaceReadOnly;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => _metadataLoad ??= Task.WhenAll(RefreshTransactionAsync(), LoadRootsAsync());

    /// <summary>How the explorer lays out the objects; set from the connector when the session opens.</summary>
    public ExplorerLayout Layout { get; set; } = ExplorerLayout.Default;

    /// <summary>Whether the objects of the root were read; <c>false</c> while they load or when they could not be read.</summary>
    public bool RootsLoaded { get; private set; }

    /// <summary>Why the objects of the root could not be read, or <c>null</c>.</summary>
    public string? RootsError { get; private set; }

    /// <summary>Whether the root has more objects than the explorer shows.</summary>
    public bool RootsTruncated { get; private set; }

    private readonly Dictionary<Application.Abstractions.Connectors.SchemaFolder, LazyObjectsFolderViewModel> _rootLazy = [];

    /// <summary>The folders read on their own of a database that holds its objects at the root (Firebird).</summary>
    internal IReadOnlyDictionary<Application.Abstractions.Connectors.SchemaFolder, LazyObjectsFolderViewModel> RootLazyFolders()
    {
        foreach (var (folder, kind) in LazyObjectsFolderViewModel.LazyFolders)
        {
            if (Layout.Folders.Contains(folder) && !_rootLazy.ContainsKey(folder))
            {
                _rootLazy[folder] = new LazyObjectsFolderViewModel(this, null, kind);
            }
        }

        return _rootLazy;
    }

    /// <summary>Whether <see cref="Objects"/> is being filled; <see cref="RootsChanged"/> follows, so nobody redraws once per object.</summary>
    internal bool IsReplacingRoots { get; private set; }

    /// <summary>The roots finished loading, successfully or not.</summary>
    public event EventHandler? RootsChanged;

    /// <summary>The object filter was applied to the nodes.</summary>
    public event EventHandler? FilterApplied;

    private Task LoadRootsAsync() => RefreshObjectsAsync();

    /// <summary>Loads the children of <paramref name="parent"/> (or the roots).</summary>
    internal Task<LoadedObjects> LoadChildrenAsync(MetadataNodeViewModel? parent) => LoadObjectsAsync(parent?.Object.Id, null);

    /// <summary>Loads the children of an object; with a <paramref name="kind"/>, what one of its folders lists.</summary>
    internal async Task<LoadedObjects> LoadObjectsAsync(string? parentId, DatabaseObjectKind? kind)
    {
        var query = new MetadataQuery(parentId, kind, null, MetadataLimit + 1, null);
        var result = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, query, CancellationToken.None));

        if (result.IsFailure)
        {
            MetadataError = Strings.Format(Strings.WorkspaceMetadataFailed, Messages.Translate(result.Error.Message));
            return new LoadedObjects([], MetadataError, false);
        }

        MetadataError = null;
        return new LoadedObjects([.. result.Value.Take(MetadataLimit).Select(o => new MetadataNodeViewModel(this, o))], null, result.Value.Count > MetadataLimit);
    }

    /// <summary>Applies <see cref="ObjectFilter"/> again, e.g. after children load.</summary>
    internal void ReapplyFilter()
    {
        var filter = ObjectFilter.Trim();
        foreach (var node in Objects)
        {
            node.ApplyFilter(filter);
        }

        foreach (var lazy in _rootLazy.Values.SelectMany(f => f.Objects))
        {
            lazy.ApplyFilter(filter);
        }

        FilterApplied?.Invoke(this, EventArgs.Empty);
    }

    partial void OnObjectFilterChanged(string value) => ReapplyFilter();

    /// <summary>Identifiers of the tables the panel does not show, chosen in the table filter.</summary>
    internal HashSet<string> HiddenTables { get; } = [];


    private bool CanOpenData() =>
        SelectedNode is { IsPlaceholder: false, Object.Kind: DatabaseObjectKind.Table or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView };

    internal Task<TResult> RunAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> action)
        where TUseCase : notnull => _useCases.RunAsync(action);

    /// <summary>Opens the selected table or view as a paged grid in the active tab (RF-MDA-030).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenData))]
    private Task OpenDataAsync() => OpenTableAsync(SelectedNode!);

    /// <summary>The name of the table of a command that reads a single one, or <c>null</c>.</summary>
    internal string? TableReadBy(string sql) => _simpleSelect.Analyze(Profile.ConnectorId, sql)?.Table;

    /// <summary>The loaded table that a simple single-table <c>SELECT</c> reads, when there is exactly one (ADR-MDA-021).</summary>
    internal MetadataNodeViewModel? FindSourceTable(string sql)
    {
        var source = _simpleSelect.Analyze(Profile.ConnectorId, sql);
        if (source is null)
        {
            return null;
        }

        var found = new List<MetadataNodeViewModel>();
        void Walk(IEnumerable<MetadataNodeViewModel> level)
        {
            foreach (var node in level)
            {
                if (!node.IsPlaceholder && node.Object.Kind == DatabaseObjectKind.Table
                    && string.Equals(node.Object.Name, source.Table, StringComparison.OrdinalIgnoreCase)
                    && (source.Schema is null || string.Equals(node.Object.Schema, source.Schema, StringComparison.OrdinalIgnoreCase)))
                {
                    found.Add(node);
                }

                Walk(node.Children);
            }
        }

        Walk(Objects);
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>Opens a table or view as a paged, editable grid in the active tab.</summary>
    internal async Task<TableBrowserViewModel> OpenTableAsync(MetadataNodeViewModel node)
    {
        var browser = new TableBrowserViewModel(this, node.Object.Id, node.Object.Name, node.Object.Kind == DatabaseObjectKind.Table);
        EnsureTab();
        var tab = ActiveTab;
        tab.AttachAnalysis(browser.Grid, null);
        tab.Results.Add(browser.Grid);
        tab.SelectedResult = browser.Grid;
        await browser.OpenAsync();
        return browser;
    }

    /// <summary>The administrative action in progress on the selected object, if any.</summary>
    [ObservableProperty]
    private AdminActionViewModel? _admin;

    private bool CanAdmin(DatabaseObjectKind kind) =>
        !Profile.ReadOnly && SelectedNode is { IsPlaceholder: false } node && node.Object.Kind == kind;

    private bool CanCreateTable() => CanAdmin(DatabaseObjectKind.Schema);

    // A foreign table is not changed from here: its data is not in the database (ADR-MDA-070).
    private bool CanAdminTable() => CanAdmin(DatabaseObjectKind.Table) && !SelectedNode!.Object.IsForeign;

    private Task StartAdminAsync(AdminActionKind kind)
    {
        Admin = new AdminActionViewModel(this, SelectedNode!, kind);
        return Admin.StartAsync();
    }

    /// <summary>Creates a table in the selected schema (RF-MDA-012).</summary>
    [RelayCommand(CanExecute = nameof(CanCreateTable))]
    private Task CreateTableAsync() => StartAdminAsync(AdminActionKind.CreateTable);

    /// <summary>Renames the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task RenameTableAsync() => StartAdminAsync(AdminActionKind.RenameTable);

    /// <summary>Removes every row of the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task TruncateTableAsync() => StartAdminAsync(AdminActionKind.TruncateTable);

    /// <summary>Vacuums the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task VacuumTableAsync() => StartAdminAsync(AdminActionKind.VacuumTable);

    private bool CanVacuumDatabase() => !Profile.ReadOnly;

    /// <summary>Vacuums the whole database.</summary>
    [RelayCommand(CanExecute = nameof(CanVacuumDatabase))]
    private Task VacuumDatabaseAsync()
    {
        Admin = new AdminActionViewModel(this, null, AdminActionKind.VacuumDatabase);
        return Admin.StartAsync();
    }

    /// <summary>Drops the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task DropTableAsync() => StartAdminAsync(AdminActionKind.DropTable);

    /// <summary>Creates an index on the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task CreateIndexAsync() => StartAdminAsync(AdminActionKind.CreateIndex);

    /// <summary>Drops an index of the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task DropIndexAsync() => StartAdminAsync(AdminActionKind.DropIndex);

    private bool CanAdminSchema() => CanAdmin(DatabaseObjectKind.Schema);

    private bool CanDropView() => CanAdmin(DatabaseObjectKind.View) || CanAdmin(DatabaseObjectKind.MaterializedView);

    /// <summary>Creates a schema (ADR-MDA-093).</summary>
    [RelayCommand(CanExecute = nameof(CanAdminSchema))]
    private Task CreateSchemaAsync() => StartAdminAsync(AdminActionKind.CreateSchema);

    /// <summary>Drops the selected schema.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminSchema))]
    private Task DropSchemaAsync() => StartAdminAsync(AdminActionKind.DropSchema);

    /// <summary>Drops the selected view.</summary>
    [RelayCommand(CanExecute = nameof(CanDropView))]
    private Task DropViewAsync() => StartAdminAsync(AdminActionKind.DropView);

    private bool CanDropObject() => !Profile.ReadOnly && SelectedNode is { IsPlaceholder: false };

    /// <summary>Drops the selected routine, trigger, sequence, type or synonym.</summary>
    [RelayCommand(CanExecute = nameof(CanDropObject))]
    private Task DropObjectAsync() => StartAdminAsync(AdminActionKind.DropObject);

    private bool CanRefreshView() => CanAdmin(DatabaseObjectKind.MaterializedView);

    /// <summary>Reads the query of the selected materialized view again.</summary>
    [RelayCommand(CanExecute = nameof(CanRefreshView))]
    private Task RefreshViewAsync() => StartAdminAsync(AdminActionKind.RefreshMaterializedView);

    private bool CanEditDefinition() => SelectedNode is { IsPlaceholder: false };

    /// <summary>Opens, in a new tab, the script that replaces the selected object. Nothing runs.</summary>
    [RelayCommand(CanExecute = nameof(CanEditDefinition))]
    private async Task EditDefinitionAsync()
    {
        if (SelectedNode is not { } node)
        {
            return;
        }

        var session = Session.SessionId.Value;
        var id = node.Object.Id;
        var script = await _useCases.RunAsync<IGetCreateScriptUseCase, Result<string>>(u => u.ExecuteForEditAsync(session, id, CancellationToken.None));
        if (script.IsFailure)
        {
            ActiveTab.Status = ErrorTexts.Describe(script.Error!.Code, script.Error.Message);
            return;
        }

        OpenInNewTab(script.Value + "\n");
    }

    private bool CanAlterSequence() => CanAdmin(DatabaseObjectKind.Sequence);

    /// <summary>Changes the settings of the selected sequence.</summary>
    [RelayCommand(CanExecute = nameof(CanAlterSequence))]
    private Task AlterSequenceAsync() => StartAdminAsync(AdminActionKind.AlterSequence);

    /// <summary>The form of a new sequence of a schema; a database without schemas passes <c>null</c>.</summary>
    public Task NewSequenceAsync(MetadataNodeViewModel? schema)
    {
        Admin = new AdminActionViewModel(this, schema, AdminActionKind.CreateSequence);
        return Admin.StartAsync();
    }

    internal void CloseAdmin() => Admin = null;

    /// <summary>Refreshes the explorer after an administrative action and closes what showed the old table.</summary>
    internal async Task AfterAdminActionAsync(MetadataNodeViewModel node, AdminActionKind kind)
    {
        // A new schema is beside the one it was asked from, not inside it.
        var container = kind == AdminActionKind.CreateTable ? node : FindParent(node);
        var removed = kind is AdminActionKind.RenameTable or AdminActionKind.DropTable or AdminActionKind.DropView or AdminActionKind.DropSchema or AdminActionKind.DropObject;
        if (removed)
        {
            foreach (var browser in Tabs.SelectMany(t => t.Results).Select(r => r.Browser).Where(b => b is not null && b.ObjectId == node.Object.Id).ToList())
            {
                CloseBrowser(browser!);
            }
        }

        if (container is not null)
        {
            await container.ReloadChildrenAsync();
        }
        else
        {
            await RefreshObjectsAsync();
        }

        if (removed)
        {
            SelectedNode = null;
        }
    }

    /// <summary>Reads the objects of the database again (F5 on the connection).</summary>
    public async Task RefreshObjectsAsync()
    {
        var roots = await LoadChildrenAsync(null);
        RootsLoaded = false;
        IsReplacingRoots = true;
        try
        {
            Objects.Clear();
            foreach (var root in roots.Nodes)
            {
                Objects.Add(root);
            }
        }
        finally
        {
            IsReplacingRoots = false;
        }

        RootsLoaded = roots.Error is null;
        RootsError = roots.Error;
        RootsTruncated = roots.Truncated;
        RootsChanged?.Invoke(this, EventArgs.Empty);
        ReapplyFilter();
        foreach (var folder in _rootLazy.Values)
        {
            await folder.InvalidateAsync();
        }
    }

    /// <summary>The indexes or triggers of <paramref name="table"/> may have changed: the folders that list them forget what they read.</summary>
    internal async Task InvalidateTableFoldersOfAsync(MetadataNodeViewModel table)
    {
        if (FindParent(table) is { } container)
        {
            await container.InvalidateTableFoldersAsync();
        }
        else if (Objects.Contains(table))
        {
            foreach (var folder in new[] { Application.Abstractions.Connectors.SchemaFolder.Indexes, Application.Abstractions.Connectors.SchemaFolder.Triggers })
            {
                if (_rootLazy.TryGetValue(folder, out var line))
                {
                    await line.InvalidateAsync();
                }
            }
        }
    }

    private MetadataNodeViewModel? FindParent(MetadataNodeViewModel node)
    {
        MetadataNodeViewModel? Search(IEnumerable<MetadataNodeViewModel> level)
        {
            foreach (var candidate in level)
            {
                if (candidate.Children.Contains(node))
                {
                    return candidate;
                }

                if (Search(candidate.Children) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        return Search(Objects);
    }

    /// <summary>Removes an opened table from the tab that shows it.</summary>
    internal void CloseBrowser(TableBrowserViewModel browser)
    {
        foreach (var tab in Tabs)
        {
            if (tab.Results.FirstOrDefault(r => ReferenceEquals(r.Browser, browser)) is { } grid)
            {
                tab.Results.Remove(grid);
            }
        }
    }

    /// <summary>
    /// Suggestions for Ctrl+Space (RF-MDA-021): keywords plus the objects the explorer has loaded; after
    /// <c>name.</c> the children of that object are loaded first, so a table's columns appear on demand.
    /// </summary>
    public async Task<EditorCompletion?> GetCompletionAsync(CancellationToken cancellationToken)
    {
        var text = Document.GetText();
        var dialect = DialectId;
        var context = _completion.Analyze(dialect, text, Document.CaretOffset);
        if (!context.CanComplete)
        {
            return null;
        }

        if (context.Qualifier is { } qualifier)
        {
            foreach (var node in Flatten(Objects).Where(n => IsQualifier(n.Object.Kind)
                && string.Equals(n.Object.Name, qualifier, StringComparison.OrdinalIgnoreCase)))
            {
                await node.EnsureLoadedAsync();
            }
        }

        var known = new List<SqlKnownObject>();
        CollectKnown(Objects, null, known);
        cancellationToken.ThrowIfCancellationRequested();
        var items = await Task.Run(() => _completion.Complete(dialect, text, context, known), cancellationToken);
        var suggestions = items.Select(i => new EditorCompletionItem(i.Label, i.InsertText, i.Kind.ToString().ToLowerInvariant(), i.Detail)).ToList();
        AddSnippetSuggestions(suggestions, dialect, text, context);
        return new EditorCompletion(context.ReplaceStart, context.ReplaceLength, suggestions);
    }

    private static bool IsQualifier(DatabaseObjectKind kind) =>
        kind is DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema or DatabaseObjectKind.Table
            or DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView;

    private static IEnumerable<MetadataNodeViewModel> Flatten(IEnumerable<MetadataNodeViewModel> nodes)
    {
        foreach (var node in nodes.Where(n => !n.IsPlaceholder))
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static void CollectKnown(IEnumerable<MetadataNodeViewModel> nodes, string? parent, List<SqlKnownObject> known)
    {
        foreach (var node in nodes.Where(n => !n.IsPlaceholder))
        {
            SqlCompletionKind? kind = node.Object.Kind switch
            {
                DatabaseObjectKind.Catalog or DatabaseObjectKind.Schema => SqlCompletionKind.Schema,
                DatabaseObjectKind.Table => SqlCompletionKind.Table,
                DatabaseObjectKind.View or DatabaseObjectKind.MaterializedView => SqlCompletionKind.View,
                DatabaseObjectKind.Column => SqlCompletionKind.Column,
                _ => null,
            };

            if (kind is { } k)
            {
                known.Add(new SqlKnownObject(node.Object.Name, k, parent, node.Detail.Length == 0 ? null : node.Detail));
            }

            CollectKnown(node.Children, node.Object.Name, known);
        }
    }

    /// <summary>Opens a tab with this text, as an unsaved script.</summary>
    public void OpenInNewTab(string text) => AddTab(text);

    /// <summary>Opens an empty tab (Ctrl+E).</summary>
    [RelayCommand]
    private void NewTab() => AddTab();

    /// <summary>Closes a tab (Ctrl+W closes the active one); a tab with unsaved changes asks first.</summary>
    [RelayCommand]
    private void CloseTab(SqlEditorTabViewModel? tab)
    {
        tab ??= ActiveTab;
        if (!Tabs.Contains(tab))
        {
            return;
        }

        if (tab.IsDirty)
        {
            ActiveTab = tab;
            PendingClose = tab;
            return;
        }

        RemoveTab(tab);
    }

    /// <summary>Saves the tab that asked, then closes it; stays open if saving fails or is cancelled.</summary>
    [RelayCommand]
    private async Task SaveAndCloseAsync()
    {
        if (PendingClose is { } tab && await SaveTabAsync(tab, forcePicker: false))
        {
            RemoveTab(tab);
        }
    }

    /// <summary>Closes the tab that asked and drops its changes.</summary>
    [RelayCommand]
    private void DiscardAndClose()
    {
        if (PendingClose is { } tab)
        {
            RemoveTab(tab);
        }
    }

    /// <summary>Keeps the tab open.</summary>
    [RelayCommand]
    private void KeepOpen() => PendingClose = null;

    /// <summary>Shows the next tab (Ctrl+Tab).</summary>
    [RelayCommand]
    private void NextTab() => Step(1);

    /// <summary>Shows the previous tab (Ctrl+Shift+Tab).</summary>
    [RelayCommand]
    private void PreviousTab() => Step(-1);

    private void Step(int direction)
    {
        if (Tabs.Count == 0)
        {
            return;
        }

        var index = Tabs.IndexOf(ActiveTab);
        ActiveTab = Tabs[(index + direction + Tabs.Count) % Tabs.Count];
    }

    private void RemoveTab(SqlEditorTabViewModel tab)
    {
        if (tab.IsRunning)
        {
            tab.ExecuteCommand.Cancel();
        }

        var index = Tabs.IndexOf(tab);
        var wasActive = ReferenceEquals(ActiveTab, tab);
        Tabs.Remove(tab);
        ScheduleDraftSave();
        if (ReferenceEquals(PendingClose, tab))
        {
            PendingClose = null;
        }

        if (Tabs.Count == 0)
        {
            // No new editor: the area stays empty until the user asks for one.
            ActiveTab = new SqlEditorTabViewModel(this, _documents.Create(), Strings.Format(Strings.EditorUntitled, _untitledCount + 1));
        }
        else if (wasActive)
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }

        OnTabRunningChanged();
    }

    /// <summary>Opens a script in a tab (Ctrl+O); a file already open is just shown, and an empty untitled tab is reused.</summary>
    [RelayCommand]
    private async Task OpenFileAsync()
    {
        if (await _files.PickOpenPathAsync(CancellationToken.None) is { } path)
        {
            await OpenPathAsync(path);
        }
    }

    /// <summary>Opens a script file in a tab; used by the file dialog and by the project.</summary>
    public async Task OpenPathAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        if (Tabs.FirstOrDefault(t => t.FilePath is { } p && string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) is { } open)
        {
            ActiveTab = open;
            return;
        }

        var result = await _files.ReadAsync(full, CancellationToken.None);
        if (result.IsFailure)
        {
            ActiveTab.ShowStatus(Strings.Format(Strings.ScriptOpenFailed, Messages.Translate(result.Error.Message)), error: true);
            return;
        }

        var tab = Tabs.Contains(ActiveTab) && ActiveTab.IsPristine ? ActiveTab : AddTab();
        tab.Load(result.Value);
    }

    /// <summary>Saves the active tab (Ctrl+S); an unnamed tab asks for a path.</summary>
    [RelayCommand]
    private Task SaveAsync() => HasTabs ? SaveTabAsync(ActiveTab, forcePicker: false) : Task.CompletedTask;

    /// <summary>Saves the active tab under another name (Ctrl+Shift+S).</summary>
    [RelayCommand]
    private Task SaveAsAsync() => HasTabs ? SaveTabAsync(ActiveTab, forcePicker: true) : Task.CompletedTask;

    private async Task<bool> SaveTabAsync(SqlEditorTabViewModel tab, bool forcePicker)
    {
        var path = tab.FilePath;
        if (path is null || forcePicker)
        {
            path = await _files.PickSavePathAsync(tab.FilePath is null ? tab.Name + ".sql" : Path.GetFileName(tab.FilePath), CancellationToken.None);
            if (path is null)
            {
                return false;
            }
        }

        var sameFile = tab.FilePath is { } opened && string.Equals(opened, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        if (sameFile && tab.FileStamp is { } known && ScriptFileStore.Stamp(path) is { } now && now != known)
        {
            // Saving again, after the warning, keeps the version of the editor.
            tab.FileStamp = now;
            tab.ShowStatus(Strings.Format(Strings.ScriptChangedOutside, tab.Name), error: true);
            return false;
        }

        var result = await _files.WriteAsync(path, tab.Document.GetText(), tab.Encoding, CancellationToken.None);
        if (result.IsFailure)
        {
            tab.ShowStatus(Strings.Format(Strings.ScriptSaveFailed, Messages.Translate(result.Error.Message)), error: true);
            return false;
        }

        tab.MarkSaved(Path.GetFullPath(path));
        tab.FileStamp = ScriptFileStore.Stamp(path);
        tab.ShowStatus(Strings.Format(Strings.EditorSaved, tab.Name), error: false);
        return true;
    }

    /// <summary>Whether the session waits for the answer to "close and lose the unsaved changes?".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingSessionCloseText))]
    private bool _hasPendingSessionClose;

    /// <summary>The warning about the tabs with unsaved changes.</summary>
    public string PendingSessionCloseText => HasOpenTransaction
        ? Strings.TransactionCloseQuestion
        : Strings.Format(Strings.SessionCloseUnsaved, Tabs.Count(t => t.IsDirty || t.Results.Any(r => r.Browser?.HasPending == true)));

    /// <summary>Label.</summary>
    public string CloseAnywayText => Strings.SessionCloseAnyway;

    /// <summary>Keeps the session open.</summary>
    [RelayCommand]
    private void CancelCloseSession() => HasPendingSessionClose = false;

    /// <summary>Closes the session and gives up the unsaved changes of its tabs.</summary>
    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task ConfirmCloseSessionAsync()
    {
        HasPendingSessionClose = false;
        await CloseSessionAsync(discardChanges: true);
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task CloseAsync()
    {
        await RefreshTransactionAsync();
        if (HasOpenTransaction || Tabs.Any(t => t.IsDirty || t.Results.Any(r => r.Browser?.HasPending == true)))
        {
            OnPropertyChanged(nameof(PendingSessionCloseText));
            PendingClose = null;
            HasPendingSessionClose = true;
            // The question is inside the session page, whose tab may be closed.
            _host.Activate(this);
            return;
        }

        await CloseSessionAsync(discardChanges: false);
    }

    /// <summary>Whether the session is being closed: it takes no more work.</summary>
    internal bool IsClosing { get; private set; }

    private async Task CloseSessionAsync(bool discardChanges)
    {
        IsClosing = true;
        PendingClose = null;
        foreach (var tab in Tabs.Where(t => t.IsRunning))
        {
            tab.ExecuteCommand.Cancel();
        }

        if (_draftsReady)
        {
            // Changes the user gave up must not come back as drafts; tabs without changes keep their place.
            _draftTimer?.Cancel();
            await SaveDraftsAsync(onlyUnchanged: discardChanges);
            if (discardChanges)
            {
                _draftsReady = false;
            }
        }

        var result = await _useCases.RunAsync<ICloseSessionUseCase, Result<Unit>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, CancellationToken.None));

        // A session that is already gone (closed elsewhere or failed) still leaves the workspace.
        if (result.IsFailure && result.Error.Category != ErrorCategory.NotFound)
        {
            IsClosing = false;
            ActiveTab.ShowStatus(Strings.Format(Strings.WorkspaceCloseFailed, Messages.Translate(result.Error.Message)), error: true);
            return;
        }

        _host.Close(this);
    }
}
