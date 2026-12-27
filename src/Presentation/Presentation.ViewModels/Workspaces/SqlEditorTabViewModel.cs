using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Editor;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Map;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// One editor tab of a session: its document, its file, and the results of its last execution (RF-MDA-020).
/// Tabs of a session share the session, which runs one operation at a time, so Run is disabled in the
/// other tabs while one runs.
/// </summary>
public sealed partial class SqlEditorTabViewModel : ViewModelBase
{
    private readonly SessionWorkspaceViewModel _owner;
    private string _untitledName;
    private bool _documentHasText;
    private bool _stillKeeping;
    private int _savedVersion;

    internal SqlEditorTabViewModel(SessionWorkspaceViewModel owner, IEditorDocument document, string untitledName)
    {
        _owner = owner;
        _untitledName = untitledName;
        Document = document;
        _documentHasText = document.Length > 0;
        _savedVersion = document.Version;
        document.Changed += OnDocumentChanged;
    }

    /// <summary>Stable identifier of the tab, so its saved draft is updated in place.</summary>
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The SQL text. There is no <c>string</c> property bound to each key stroke (large documents).</summary>
    public IEditorDocument Document { get; }

    /// <summary>Result sets of the last execution.</summary>
    public ObservableCollection<ResultGridViewModel> Results { get; } = [];

    /// <summary>The file this tab is saved to, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string? _filePath;

    /// <summary>Encoding and line ending used to save the file.</summary>
    public ScriptEncoding Encoding { get; internal set; } = ScriptEncoding.Default;

    /// <summary>Whether the text changed since it was opened or saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private bool _isDirty;

    /// <summary>Selected result set.</summary>
    [ObservableProperty]
    private ResultGridViewModel? _selectedResult;

    /// <summary>Outcome of the last execution or file action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> reports a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>What the user must confirm before the last command runs (ADR-MDA-015), if anything.</summary>
    [ObservableProperty]
    private ConfirmationPromptViewModel? _confirmation;

    private QueryExecutionRequest? _confirmedRequest;
    private QueryExecutionRequest? _awaitingRequest;

    /// <summary>Whether a statement is running in this tab.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>File name, or the untitled name.</summary>
    public string Name => FilePath is null ? _untitledName : Path.GetFileName(FilePath);

    /// <summary>The name, marked when there are unsaved changes.</summary>
    public string DisplayName => IsDirty ? "• " + Name : Name;

    /// <summary>Whether <see cref="Status"/> is set.</summary>
    public bool HasStatus => Status is not null;

    /// <summary>Whether the tab is empty, unnamed and unchanged, so opening a file may reuse it.</summary>
    internal void Rename(string name)
    {
        _untitledName = name;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(DisplayName));
    }

    /// <summary>Whether the next run keeps the results already shown.</summary>
    internal bool KeepResults { get; set; }

    internal bool IsPristine => FilePath is null && !IsDirty && Document.Length == 0;

    /// <summary>Marks the current text as saved.</summary>
    internal void MarkSaved(string path)
    {
        FilePath = path;
        _savedVersion = Document.Version;
        IsDirty = false;
        _owner.ScheduleDraftSave();
    }

    /// <summary>Replaces the text with the content of a file that was just read; the tab is clean afterwards.</summary>
    /// <summary>The state of the file when last read or written.</summary>
    internal string? FileStamp { get; set; }

    internal void Load(ScriptFileContent file)
    {
        FileStamp = file.Stamp;
        Document.SetText(file.Text);
        Encoding = file.Encoding;
        MarkSaved(file.Path);
        StatusIsError = false;
        Status = file.FellBackToLatin1 ? Strings.Format(Strings.EditorLatin1Fallback, Name) : null;
    }

    // Reads the file again after another tool changed it; only for a tab without changes.
    internal async Task ReloadAsync()
    {
        if (FilePath is not { } path || ScriptFileStore.Stamp(path) is not { } now || now == FileStamp)
        {
            return;
        }

        var read = await _owner.Files.ReadAsync(path, CancellationToken.None);
        if (read.IsSuccess && !IsDirty)
        {
            Load(read.Value);
        }
    }

    internal void ShowStatus(string message, bool error)
    {
        StatusIsError = error;
        Status = message;
    }

    /// <summary>
    /// Inserts line breaks into the very long lines, between tokens only (the editor is read-only while a
    /// line is too long; with shorter lines it becomes editable again).
    /// </summary>
    [RelayCommand]
    private void BreakLongLines()
    {
        var result = _owner.BreakLongLines(Document.GetText());
        if (!result.Complete)
        {
            ShowStatus(Strings.EditorBreakIncomplete, error: true);
        }
        else if (result.BreaksInserted == 0)
        {
            ShowStatus(Strings.EditorBreakNothing, error: true);
        }
        else
        {
            Document.SetText(result.Text);
            ShowStatus(Strings.Format(Strings.EditorBreakDone, result.BreaksInserted, result.LongestLine), error: false);
        }
    }

    internal void RefreshCanExecute()
    {
        ExecuteCommand.NotifyCanExecuteChanged();
        ExplainCommand.NotifyCanExecuteChanged();
    }

    // Only a change between empty and not empty matters for Run, and dirtiness for the tab title: never each key stroke.
    private void OnDocumentChanged(object? sender, EditorDocumentChangedEventArgs e)
    {
        var dirty = Document.Version != _savedVersion;
        if (dirty != IsDirty)
        {
            IsDirty = dirty;
        }

        _owner.ScheduleDraftSave();

        var hasText = Document.Length > 0;
        if (hasText != _documentHasText)
        {
            _documentHasText = hasText;
            ExecuteCommand.NotifyCanExecuteChanged();
            ExplainCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Runs the command that asked for confirmation, with its single-use token.</summary>
    [RelayCommand]
    private async Task ConfirmRunAsync()
    {
        if (Confirmation is not { } prompt || _awaitingRequest is not { } request)
        {
            return;
        }

        KeepResults = _stillKeeping;
        _confirmedRequest = request with { ConfirmationToken = prompt.Token };
        _awaitingRequest = null;
        Confirmation = null;
        await ExecuteCommand.ExecuteAsync(null);
    }

    /// <summary>Gives up the command that asked for confirmation; nothing was sent.</summary>
    [RelayCommand]
    private void CancelConfirmation()
    {
        Confirmation = null;
        _awaitingRequest = null;
        Status = Strings.ConfirmCancelledStatus;
    }

    private bool CanExecute() => _documentHasText && !_owner.IsBusy;

    /// <summary>The export of what <paramref name="sql"/> returned; it re-runs the text as one read (ADR-MDA-019).</summary>
    private ExportViewModel? CreateExport(string? sql) =>
        sql is null
            ? null
            : new ExportViewModel(_owner, "result", () => new ExportRequest(
                _owner.Session.SessionId.Value, null, null, [], [], sql, ExportFormat.Csv, new ExportOptions(InsertTarget: "result"), string.Empty, true));

    private void AddResults(QueryExecutionSummaryDto summary, string? sql)
    {
        var shown = Results.Count;
        for (var i = 0; i < summary.ResultPages.Count; i++)
        {
            var table = summary.ResultPages.Count == 1 && sql is not null ? _owner.TableReadBy(sql) : null;
            var grid = new ResultGridViewModel(shown + i + 1, summary.ResultPages[i], table) { Export = CreateExport(sql), Files = _owner.Files, Statement = sql?.ReplaceLineEndings(" ").Trim() ?? string.Empty };
            grid.CloseTab = new RelayCommand(() =>
            {
                if (!grid.HasPendingChanges)
                {
                    Results.Remove(grid);
                }
            });
            if (sql is not null && summary.ResultPages.Count == 1 && _owner.Splitter.Split(_owner.DialectId, sql).Statements.Count == 1)
            {
                grid.Rerun = size => RerunAsync(sql, size);
            }

            AttachAnalysis(grid, grid.Rerun is null ? null : sql);
            Results.Add(grid);
        }

        SelectedResult = Results.Count > shown ? Results[shown] : Results.FirstOrDefault();
    }

    // Grouping and calculations of a grid; what it produces opens as another result of this tab (ADR-MDA-075).
    internal void AttachAnalysis(ResultGridViewModel grid, string? sql)
    {
        grid.Reprojector = MapReprojection.For(_owner);
        grid.Analysis = new AnalysisViewModel(_owner, grid, sql, calculated =>
        {
            calculated.CloseTab = new RelayCommand(() => Results.Remove(calculated));
            AttachAnalysis(calculated, null);
            Results.Add(calculated);
            SelectedResult = calculated;
        });
    }

    internal int NextCalculationNumber => Results.Count(r => r.ScopeNote is not null) + 1;

    // Lets the rows of a result that reads one table be edited where they are (ADR-MDA-057).
    private async Task AttachEditorAsync(string sql)
    {
        if (Results.Where(r => r.Browser is null).ToList() is not [{ } grid] || _owner.FindSourceTable(sql) is not { } source)
        {
            return;
        }

        var request = new BrowseTableRequest(_owner.Session.SessionId.Value, source.Object.Id, null, [], [], 1, null, 0);
        var page = await _owner.RunAsync<IBrowseTableDataUseCase, Result<DataPageDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
        if (page.IsSuccess && Results.Contains(grid))
        {
            grid.AttachEditor(new TableBrowserViewModel(
                _owner, source.Object.Id, source.Name, grid, page.Value.Columns, () => grid.RefreshCommand.ExecuteAsync(null)));
        }
    }

    private async Task<QueryResultPageDto?> RerunAsync(string sql, int size)
    {
        var request = new QueryExecutionRequest(
            _owner.Session.SessionId.Value, sql, QueryExecutionMode.Script, null, new Dictionary<string, object?>(), MaxRows: size, RequireRead: true);
        var result = await _owner.UseCases.RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(
            uc => uc.ExecuteAsync(request, null, CancellationToken.None));
        if (result.IsSuccess && result.Value is { Succeeded: true, Confirmation: null, ResultPages: [{ } page] })
        {
            StatusIsError = false;
            Status = null;
            return page;
        }

        StatusIsError = true;
        Status = Strings.Format(Strings.WorkspaceFailed, result.IsFailure ? ErrorTexts.Describe(result.Error.Code, result.Error.Message) : ErrorTexts.Describe(result.Value.ErrorCode, result.Value.ErrorMessage));
        UserNotices.Post(true, Status);
        return null;
    }

    private void AddPlan(PlanViewModel plan, string sql)
    {
        var grid = new ResultGridViewModel(Strings.Format(plan.Measured ? Strings.PlanMeasuredTabTitle : Strings.PlanTabTitle, Results.Count + 1), plan, sql.ReplaceLineEndings(" ").Trim());
        grid.CloseTab = new RelayCommand(() => Results.Remove(grid));
        Results.Add(grid);
        SelectedResult = grid;
    }

    // The plan of the selection, or of the statement under the caret, in a result tab of its own (ADR-MDA-066). Nothing runs.
    [RelayCommand(CanExecute = nameof(CanExecute), AllowConcurrentExecutions = false)]
    private async Task ExplainAsync(CancellationToken cancellationToken)
    {
        var selection = Document.Selection;
        string sql;
        if (!selection.IsEmpty)
        {
            sql = Document.GetText(selection.Start, selection.Length);
        }
        else
        {
            var text = Document.GetText();
            var split = _owner.Splitter.Split(_owner.DialectId, text);
            sql = CurrentStatementLocator.Find(split.Statements, Document.CaretOffset) is { } span ? text.Substring(span.Start, span.Length) : text;
        }

        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        IsRunning = true;
        _owner.OnTabRunningChanged();
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        try
        {
            var request = new ExplainRequest(_owner.Session.SessionId.Value, sql);
            var result = await _owner.UseCases.RunAsync<IQueryAnalysisUseCases, Result<PlanTreeDto>>(uc => uc.ExplainTreeAsync(request, cancellationToken));
            if (result.IsCancelled)
            {
                Status = Strings.WorkspaceCancelled;
                return;
            }

            if (result.IsFailure)
            {
                StatusIsError = true;
                Status = result.Error!.Code == "monitor.unsupported"
                    ? Strings.PlanUnsupported
                    : Strings.Format(Strings.WorkspaceFailed, ErrorTexts.Describe(result.Error.Code, result.Error.Message));
                return;
            }

            var session = _owner.Session.SessionId.Value;
            var measurement = new PlanMeasurement(
                sql.Trim(),
                (token, cancel) => _owner.UseCases.RunAsync<IQueryAnalysisUseCases, Result<MeasuredPlanDto>>(
                    uc => uc.MeasureAsync(new MeasurePlanRequest(session, sql, token), cancel)),
                measured => AddPlan(new PlanViewModel(measured, _owner.PlanShelf), sql));
            AddPlan(new PlanViewModel(result.Value, _owner.PlanShelf, measurement), sql);
            Status = string.Empty;
        }
        finally
        {
            IsRunning = false;
            _owner.OnTabRunningChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanExecute), IncludeCancelCommand = true, AllowConcurrentExecutions = false)]
    private async Task ExecuteAsync(bool? currentStatement, CancellationToken cancellationToken)
    {
        // The selection runs when there is one; otherwise the statement under the caret (Ctrl+Enter) or the
        // whole script (F5 and the button), RF-MDA-022.
        var selection = Document.Selection;
        var selected = !selection.IsEmpty;
        var mode = selected ? QueryExecutionMode.SelectedText : currentStatement == true ? QueryExecutionMode.CurrentStatement : QueryExecutionMode.Script;
        string sql;
        if (selected)
        {
            sql = Document.GetText(selection.Start, selection.Length);
        }
        else if (mode == QueryExecutionMode.CurrentStatement)
        {
            var text = Document.GetText();
            var split = _owner.Splitter.Split(_owner.DialectId, text);
            sql = CurrentStatementLocator.Find(split.Statements, Document.CaretOffset) is { } span ? text.Substring(span.Start, span.Length) : text;
        }
        else
        {
            sql = Document.GetText();
        }

        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        if (Results.Any(r => r.Browser is null && r.HasPendingChanges))
        {
            // Running again would drop what was typed and not saved.
            StatusIsError = true;
            Status = Strings.EditSaveOrDiscard;
            return;
        }

        // A script with :name or ${name} asks for them first; a confirmed command already carries what was typed.
        ScriptValuesViewModel? values = null;
        if (_confirmedRequest is null && _owner.Parameters?.Find(_owner.DialectId, sql) is { Count: > 0 } fields)
        {
            var script = sql;
            values = new ScriptValuesViewModel(fields, _owner.RememberedValues, v => _owner.Parameters.Substitute(_owner.DialectId, script, v));
            if (_owner.AskValues is null || !await _owner.AskValues(values))
            {
                return;
            }
        }

        IsRunning = true;
        _owner.OnTabRunningChanged();
        StatusIsError = false;
        Status = Strings.WorkspaceRunning;
        // Opened tables stay; only the results of the previous run go.
        if (!KeepResults)
        {
            foreach (var old in Results.Where(r => r.Browser is null).ToList())
            {
                Results.Remove(old);
            }
        }

        Confirmation = null;
        try
        {
            var request = _confirmedRequest ?? new QueryExecutionRequest(
                _owner.Session.SessionId.Value, sql, mode, null, values?.Parameters() ?? new Dictionary<string, object?>(),
                MaxRows: TableBrowserViewModel.DefaultResultSize, Variables: values?.Variables());
            _confirmedRequest = null;
            var result = await _owner.UseCases.RunAsync<IExecuteQueryUseCase, Result<QueryExecutionSummaryDto>>(
                uc => uc.ExecuteAsync(request, null, cancellationToken));
            await _owner.RefreshTransactionAsync();

            if (result.IsCancelled)
            {
                Status = Strings.WorkspaceCancelled;
                return;
            }

            if (result.IsFailure)
            {
                StatusIsError = true;
                Status = Strings.Format(Strings.WorkspaceFailed, ErrorTexts.Describe(result.Error.Code, result.Error.Message));
                UserNotices.Post(true, Status);
                return;
            }

            if (result.Value.Confirmation is { } needed)
            {
                // Nothing ran: the Security Engine wants the user to confirm first (ADR-MDA-015).
                _awaitingRequest = request;
                _stillKeeping = KeepResults;
                Confirmation = new ConfirmationPromptViewModel(needed);
                Status = Strings.ConfirmNeeded;
                return;
            }

            if (!result.Value.Succeeded)
            {
                // A script stops at the first failure; the result sets of the statements before it stay visible.
                var failed = result.Value;
                AddResults(failed, null);
                StatusIsError = true;
                Status = failed.Statements is { Count: > 1 } ran
                    ? Strings.Format(Strings.WorkspaceStatementFailed, ran.Count, ErrorTexts.Describe(failed.ErrorCode, failed.ErrorMessage))
                    : Strings.Format(Strings.WorkspaceFailed, ErrorTexts.Describe(failed.ErrorCode, failed.ErrorMessage));
                UserNotices.Post(true, Status);
                return;
            }

            var summary = result.Value;
            // A result of a script with fields cannot be run again, exported or edited: the text alone is not what ran.
            var filled = request.Parameters.Count > 0 || request.Variables is { Count: > 0 };
            AddResults(summary, filled ? null : sql);
            if (sql is not null && !filled)
            {
                await AttachEditorAsync(sql);
            }

            Status = SelectedResult is { } first
                ? Strings.Format(Strings.WorkspaceRowsReturned, first.Rows.Count, summary.DurationMilliseconds)
                : summary.RowsAffected is { } affected
                    ? Strings.Format(Strings.WorkspaceRowsAffected, affected, summary.DurationMilliseconds)
                    : Strings.Format(Strings.WorkspaceCompleted, summary.DurationMilliseconds);
            if (summary.Reconnected)
            {
                Status = $"{Status} {Strings.SessionReconnected}";
            }
        }
        finally
        {
            KeepResults = false;
            IsRunning = false;
            _owner.OnTabRunningChanged();
        }
    }
}
