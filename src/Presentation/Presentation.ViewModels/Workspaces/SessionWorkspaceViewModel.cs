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

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// One open session: object explorer, SQL document and results (EFT stage 1 vertical flow). The SQL
/// text is an <see cref="IEditorDocument"/>, so this view model does not know the editor component
/// (ADR-MDA-001).
/// </summary>
public sealed partial class SessionWorkspaceViewModel : PageViewModel, IEditorCompletionSource, IAiEditorContext
{
    private const int MetadataPageSize = 1000;

    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _host;
    private readonly IStatementSplitter _splitter;
    private readonly ISqlDialectRegistry _dialects;
    private readonly ISqlCompletionService _completion;
    private readonly ISimpleSelectAnalyzer _simpleSelect;
    private readonly ISqlLineBreaker _lineBreaker;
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
        ISqlLineBreaker lineBreaker)
    {
        _lineBreaker = lineBreaker;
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
        ActiveTab = AddTab();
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

        var separator = Document.Length == 0 ? string.Empty : Environment.NewLine + Environment.NewLine;
        Document.Replace(Document.Length, 0, separator + sql);
        return true;
    }

    /// <summary>The editor tabs; there is always at least one.</summary>
    public ObservableCollection<SqlEditorTabViewModel> Tabs { get; } = [];

    /// <summary>The tab being edited.</summary>
    [ObservableProperty]
    private SqlEditorTabViewModel _activeTab = null!;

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

    internal string DialectId => _dialects.Resolve(Profile.ConnectorId).Id;

    /// <summary>Longest line the "break lines" action aims for.</summary>
    internal const int LineBreakTarget = 2000;

    internal SqlLineBreakResult BreakLongLines(string text) => _lineBreaker.Break(DialectId, text, LineBreakTarget);

    partial void OnActiveTabChanged(SqlEditorTabViewModel value)
    {
        foreach (var name in new[] { nameof(Document), nameof(Results), nameof(SelectedResult), nameof(Status), nameof(StatusIsError), nameof(IsRunning), nameof(ExecuteCommand), nameof(ExecuteCancelCommand) })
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
            uc => uc.ListAsync(Profile.Id, CancellationToken.None));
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
            uc => uc.SaveAsync(Profile.Id, Profile.ConnectorId, tabs, CancellationToken.None));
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
    public override string Title => _ordinal is { } n ? $"{Profile.Name} ({n})" : Profile.Name;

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

    /// <summary>Properties of the selected object (RF-MDA-011).</summary>
    public ObservableCollection<PropertyItemViewModel> Properties { get; } = [];

    /// <summary>Object selected in the explorer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(ShowDdlCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDataCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(TruncateTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(DropTableCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIndexCommand))]
    [NotifyCanExecuteChangedFor(nameof(DropIndexCommand))]
    private MetadataNodeViewModel? _selectedNode;

    /// <summary>Text that filters the loaded objects of the explorer.</summary>
    [ObservableProperty]
    private string _objectFilter = string.Empty;

    /// <summary>DDL of the selected object, once requested.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDdl))]
    [NotifyCanExecuteChangedFor(nameof(CopyDdlToEditorCommand))]
    private string? _ddl;

    /// <summary>Why the DDL is not available.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDdlMessage))]
    private string? _ddlMessage;

    /// <summary>Metadata load error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMetadataError))]
    private string? _metadataError;

    /// <summary>Whether <see cref="MetadataError"/> is set.</summary>
    public bool HasMetadataError => MetadataError is not null;

    /// <summary>Whether an object is selected.</summary>
    public bool HasSelection => SelectedNode is { IsPlaceholder: false };

    /// <summary>Whether <see cref="Ddl"/> is set.</summary>
    public bool HasDdl => Ddl is not null;

    /// <summary>Whether <see cref="DdlMessage"/> is set.</summary>
    public bool HasDdlMessage => DdlMessage is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Label.</summary>
    public string ObjectsText => Strings.WorkspaceObjects;

    /// <summary>Label.</summary>
    public string SqlHintText => Strings.WorkspaceSqlHint;

    /// <summary>Label.</summary>
    public string ExecuteText => Strings.WorkspaceExecute;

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

    /// <summary>Label.</summary>
    public string FilterText => Strings.WorkspaceFilter;

    /// <summary>Label.</summary>
    public string PropertiesText => Strings.WorkspaceProperties;

    /// <summary>Label.</summary>
    public string ShowDdlText => Strings.WorkspaceShowDdl;

    /// <summary>Label.</summary>
    public string OpenDataText => Strings.BrowseOpenData;

    /// <summary>Label.</summary>
    public string CreateTableText => Strings.AdminCreateTable;

    /// <summary>Label.</summary>
    public string RenameTableText => Strings.AdminRenameTable;

    /// <summary>Label.</summary>
    public string TruncateTableText => Strings.AdminTruncateTable;

    /// <summary>Label.</summary>
    public string DropTableText => Strings.AdminDropTable;

    /// <summary>Label.</summary>
    public string CreateIndexText => Strings.AdminCreateIndex;

    /// <summary>Label.</summary>
    public string DropIndexText => Strings.AdminDropIndex;

    /// <summary>Label.</summary>
    public string DdlToEditorText => Strings.WorkspaceDdlToEditor;

    /// <summary>Label.</summary>
    public string SelectObjectText => Strings.WorkspaceSelectObject;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync() => _metadataLoad ??= LoadRootsAsync();

    private async Task LoadRootsAsync()
    {
        var roots = await LoadChildrenAsync(null);
        foreach (var node in roots)
        {
            Objects.Add(node);
        }
    }

    /// <summary>Loads the children of <paramref name="parent"/> (or the roots).</summary>
    internal async Task<IReadOnlyList<MetadataNodeViewModel>> LoadChildrenAsync(MetadataNodeViewModel? parent)
    {
        var query = new MetadataQuery(parent?.Object.Id, null, null, MetadataPageSize, null);
        var result = await _useCases.RunAsync<IListMetadataUseCase, Result<IReadOnlyList<DatabaseObject>>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, query, CancellationToken.None));

        if (result.IsFailure)
        {
            MetadataError = Strings.Format(Strings.WorkspaceMetadataFailed, result.Error.Message);
            return [];
        }

        MetadataError = null;
        return [.. result.Value.Select(o => new MetadataNodeViewModel(this, o))];
    }

    /// <summary>Applies <see cref="ObjectFilter"/> again, e.g. after children load.</summary>
    internal void ReapplyFilter()
    {
        var filter = ObjectFilter.Trim();
        foreach (var node in Objects)
        {
            node.ApplyFilter(filter);
        }
    }

    partial void OnObjectFilterChanged(string value) => ReapplyFilter();

    /// <summary>Identifiers of the tables the panel does not show, chosen in the table filter.</summary>
    internal HashSet<string> HiddenTables { get; } = [];

    /// <summary>Whether the panel with the properties, the DDL and the table actions is open.</summary>
    [ObservableProperty]
    private bool _showProperties;

    [RelayCommand]
    private void ToggleProperties() => ShowProperties = !ShowProperties;

    partial void OnSelectedNodeChanged(MetadataNodeViewModel? value)
    {
        Ddl = null;
        DdlMessage = null;
        Properties.Clear();
        if (value is null || value.IsPlaceholder)
        {
            return;
        }

        var o = value.Object;
        Add(Strings.PropertyName, o.Name);
        Add(Strings.PropertyKind, o.Kind.ToString());
        Add(Strings.PropertySchema, o.Schema);
        Add(Strings.PropertyDataType, o.DataType);
        Add(Strings.PropertyNullable, YesNo(o.IsNullable));
        Add(Strings.PropertyPrimaryKey, YesNo(o.IsPrimaryKey));
        foreach (var (name, extra) in o.Properties)
        {
            Add(name, extra);
        }

        Add(Strings.PropertyId, o.Id);

        void Add(string name, string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Properties.Add(new PropertyItemViewModel(name, text));
            }
        }

        static string? YesNo(bool? flag) => flag is null ? null : flag.Value ? Strings.PropertyYes : Strings.PropertyNo;
    }

    private bool CanShowDdl() => HasSelection;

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
    internal async Task OpenTableAsync(MetadataNodeViewModel node)
    {
        var browser = new TableBrowserViewModel(this, node.Object.Id, node.Object.Name, node.Object.Kind == DatabaseObjectKind.Table);
        var tab = ActiveTab;
        tab.Results.Add(browser.Grid);
        tab.SelectedResult = browser.Grid;
        await browser.OpenAsync();
    }

    /// <summary>The administrative action in progress on the selected object, if any.</summary>
    [ObservableProperty]
    private AdminActionViewModel? _admin;

    private bool CanAdmin(DatabaseObjectKind kind) =>
        !Profile.ReadOnly && SelectedNode is { IsPlaceholder: false } node && node.Object.Kind == kind;

    private bool CanCreateTable() => CanAdmin(DatabaseObjectKind.Schema);

    private bool CanAdminTable() => CanAdmin(DatabaseObjectKind.Table);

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

    /// <summary>Drops the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task DropTableAsync() => StartAdminAsync(AdminActionKind.DropTable);

    /// <summary>Creates an index on the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task CreateIndexAsync() => StartAdminAsync(AdminActionKind.CreateIndex);

    /// <summary>Drops an index of the selected table.</summary>
    [RelayCommand(CanExecute = nameof(CanAdminTable))]
    private Task DropIndexAsync() => StartAdminAsync(AdminActionKind.DropIndex);

    internal void CloseAdmin() => Admin = null;

    /// <summary>Refreshes the explorer after an administrative action and closes what showed the old table.</summary>
    internal async Task AfterAdminActionAsync(MetadataNodeViewModel node, AdminActionKind kind)
    {
        var container = kind == AdminActionKind.CreateTable ? node : FindParent(node);
        if (kind is AdminActionKind.RenameTable or AdminActionKind.DropTable)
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
            var roots = await LoadChildrenAsync(null);
            Objects.Clear();
            foreach (var root in roots)
            {
                Objects.Add(root);
            }
        }

        if (kind is AdminActionKind.RenameTable or AdminActionKind.DropTable)
        {
            SelectedNode = null;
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

    /// <summary>Loads the DDL of the selected object (RF-MDA-011).</summary>
    [RelayCommand(CanExecute = nameof(CanShowDdl), AllowConcurrentExecutions = false)]
    private async Task ShowDdlAsync()
    {
        var node = SelectedNode!;
        Ddl = null;
        DdlMessage = null;
        var result = await _useCases.RunAsync<IGetCreateScriptUseCase, Result<string>>(
            uc => uc.ExecuteAsync(Session.SessionId.Value, node.Object.Id, CancellationToken.None));
        if (!ReferenceEquals(node, SelectedNode))
        {
            return;
        }

        if (result.IsSuccess)
        {
            Ddl = result.Value;
            return;
        }

        // Unsupported is not a failure of this object: say so plainly (RF-MDA-015).
        DdlMessage = result.IsUnsupported ? Strings.WorkspaceDdlUnsupported : Strings.Format(Strings.WorkspaceDdlFailed, result.Error.Message);
    }

    private bool CanCopyDdl() => Ddl is not null;

    /// <summary>Puts the DDL in the SQL editor, where it runs through the normal flow.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyDdl))]
    private void CopyDdlToEditor() => Document.SetText(Ddl!);

    /// <summary>
    /// Suggestions for Ctrl+Space (RF-MDA-021): keywords plus the objects the explorer has loaded; after
    /// <c>name.</c> the children of that object are loaded first, so a table's columns appear on demand.
    /// </summary>
    public async Task<EditorCompletion?> GetCompletionAsync(CancellationToken cancellationToken)
    {
        var text = Document.GetText();
        var dialect = _dialects.Resolve(Profile.ConnectorId).Id;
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
        return new EditorCompletion(
            context.ReplaceStart,
            context.ReplaceLength,
            [.. items.Select(i => new EditorCompletionItem(i.Label, i.InsertText, i.Kind.ToString().ToLowerInvariant(), i.Detail))]);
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
        Tabs.Remove(tab);
        ScheduleDraftSave();
        if (ReferenceEquals(PendingClose, tab))
        {
            PendingClose = null;
        }

        if (Tabs.Count == 0)
        {
            AddTab();
        }
        else if (ReferenceEquals(ActiveTab, tab))
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }

        OnTabRunningChanged();
    }

    /// <summary>Opens a script in a tab (Ctrl+O); a file already open is just shown, and an empty untitled tab is reused.</summary>
    [RelayCommand]
    private async Task OpenFileAsync()
    {
        var path = await _files.PickOpenPathAsync(CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var full = Path.GetFullPath(path);
        if (Tabs.FirstOrDefault(t => t.FilePath is { } p && string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) is { } open)
        {
            ActiveTab = open;
            return;
        }

        var result = await _files.ReadAsync(full, CancellationToken.None);
        if (result.IsFailure)
        {
            ActiveTab.ShowStatus(Strings.Format(Strings.ScriptOpenFailed, result.Error.Message), error: true);
            return;
        }

        var tab = ActiveTab.IsPristine ? ActiveTab : AddTab();
        tab.Load(result.Value);
    }

    /// <summary>Saves the active tab (Ctrl+S); an unnamed tab asks for a path.</summary>
    [RelayCommand]
    private Task SaveAsync() => SaveTabAsync(ActiveTab, forcePicker: false);

    /// <summary>Saves the active tab under another name (Ctrl+Shift+S).</summary>
    [RelayCommand]
    private Task SaveAsAsync() => SaveTabAsync(ActiveTab, forcePicker: true);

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

        var result = await _files.WriteAsync(path, tab.Document.GetText(), tab.Encoding, CancellationToken.None);
        if (result.IsFailure)
        {
            tab.ShowStatus(Strings.Format(Strings.ScriptSaveFailed, result.Error.Message), error: true);
            return false;
        }

        tab.MarkSaved(Path.GetFullPath(path));
        tab.ShowStatus(Strings.Format(Strings.EditorSaved, tab.Name), error: false);
        return true;
    }

    /// <summary>Whether the session waits for the answer to "close and lose the unsaved changes?".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingSessionCloseText))]
    private bool _hasPendingSessionClose;

    /// <summary>The warning about the tabs with unsaved changes.</summary>
    public string PendingSessionCloseText =>
        Strings.Format(Strings.SessionCloseUnsaved, Tabs.Count(t => t.IsDirty || t.Results.Any(r => r.Browser?.HasPending == true)));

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
        if (Tabs.Any(t => t.IsDirty || t.Results.Any(r => r.Browser?.HasPending == true)))
        {
            OnPropertyChanged(nameof(PendingSessionCloseText));
            PendingClose = null;
            HasPendingSessionClose = true;
            return;
        }

        await CloseSessionAsync(discardChanges: false);
    }

    private async Task CloseSessionAsync(bool discardChanges)
    {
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
            ActiveTab.ShowStatus(Strings.Format(Strings.WorkspaceCloseFailed, result.Error.Message), error: true);
            return;
        }

        _host.Close(this);
    }
}

/// <summary>One property of the selected object.</summary>
/// <param name="Name">Property name.</param>
/// <param name="Value">Property value.</param>
public sealed record PropertyItemViewModel(string Name, string Value);
