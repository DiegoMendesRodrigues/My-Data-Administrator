using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Transfer;

/// <summary>A table of the source the user may pick for a batch.</summary>
public sealed partial class BatchTableItem(TableRefDto table) : ObservableObject
{
    /// <summary>The table.</summary>
    public TableRefDto Table { get; } = table;

    /// <summary>Text shown in the list.</summary>
    public string Label { get; } = table.Schema is null ? table.Name : table.Schema + "." + table.Name;

    /// <summary>Whether the table goes.</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>0 proposal, 1 create, 2 use the existing empty one, 3 ignore.</summary>
    [ObservableProperty]
    private int _actionIndex;

    /// <summary>Name in the target; empty keeps the source name.</summary>
    [ObservableProperty]
    private string _targetName = string.Empty;

    /// <summary>Columns the user left out.</summary>
    public HashSet<string> ExcludedColumns { get; } = new(StringComparer.Ordinal);

    /// <summary>The choices of the combo box.</summary>
    public IReadOnlyList<string> Actions => [Strings.BatchActionAuto, Strings.BatchActionCreate, Strings.BatchActionUse, Strings.BatchActionIgnore];

    /// <summary>Accessible name of the target name box.</summary>
    public string TargetNameLabel => Strings.BatchTargetName;

    /// <summary>Accessible name of the action list.</summary>
    public string ActionLabel => Strings.BatchAction;
}

/// <summary>A planned table of the analysis, or the outcome of a unit.</summary>
/// <param name="Table">Table, or tables of the unit.</param>
/// <param name="Target">Target name.</param>
/// <param name="Detail">Action or message.</param>
/// <param name="Rows">Rows.</param>
/// <param name="State">State in words; the icon is never the only sign.</param>
/// <param name="Kind">Icon: Success, Warning or Failure.</param>
public sealed record BatchRow(string Table, string Target, string Detail, string Rows, string State, string Kind);

/// <summary>A decision of the plan, in the words of the user.</summary>
/// <param name="Table">Target table.</param>
/// <param name="State">Adapted, not recreated or column not copied.</param>
/// <param name="Text">What happens.</param>
/// <param name="Definition">Definition that is not recreated.</param>
/// <param name="Column">Source column that can be excluded with one click; null otherwise.</param>
/// <param name="Kind">Icon.</param>
public sealed record BatchSolutionRow(string Table, string State, string Text, string? Definition, string? Column, string Kind)
{
    /// <summary>Whether the column can be excluded.</summary>
    public bool CanExclude => Column is not null;

    /// <summary>Button text.</summary>
    public string ExcludeText => Strings.BatchExcludeColumn;
}

/// <summary>A unit that may have left tables behind.</summary>
/// <param name="Id">Record.</param>
/// <param name="Text">What to check.</param>
public sealed record BatchLeftoverRow(Guid Id, string Text)
{
    /// <summary>Button text.</summary>
    public string DismissText => Strings.BatchLeftoverDismiss;
}

/// <summary>
/// The "several tables" mode of the Transfer page (RF-MDA-044, ADR-MDA-073): pick, analyse, confirm once, follow the progress,
/// read what happened, continue, apply the suggested solutions and save the report.
/// </summary>
public sealed partial class BatchTransferViewModel : ViewModelBase
{
    private readonly TransferViewModel _page;
    private readonly IUseCaseRunner _useCases;
    private readonly IScriptFileService? _files;

    // What earlier runs transferred (source table → name in the target) and the rules the user gave up.
    private readonly Dictionary<(string?, string), string> _done = [];
    private readonly List<BatchDroppedRule> _dropped = [];
    private BatchTransferRequest? _analysed;
    private BatchTransferReportDto? _result;

    internal BatchTransferViewModel(TransferViewModel page, IUseCaseRunner useCases, IScriptFileService? files)
    {
        _page = page;
        _useCases = useCases;
        _files = files;
        Operation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OperationViewModel.IsRunning))
            {
                Refresh();
            }
        };
        page.SourceTables.CollectionChanged += (_, e) => OnSourceTablesChanged(e);
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TransferViewModel.SourceConnection) or nameof(TransferViewModel.TargetConnection))
            {
                Forget();
                Refresh();
            }
        };
        Refresh();
    }

    /// <summary>The analysis or copy that is running.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Tables of the source.</summary>
    public ObservableCollection<BatchTableItem> Tables { get; } = [];

    /// <summary>The analysed tables.</summary>
    public ObservableCollection<BatchRow> Plan { get; } = [];

    /// <summary>The decisions of the plan.</summary>
    public ObservableCollection<BatchSolutionRow> Solutions { get; } = [];

    /// <summary>The outcome of each unit.</summary>
    public ObservableCollection<BatchRow> Outcome { get; } = [];

    /// <summary>Units recorded as possibly incomplete.</summary>
    public ObservableCollection<BatchLeftoverRow> Leftovers { get; } = [];

    /// <summary>Lines of the confirmation.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand), nameof(DismissCommand))]
    private IReadOnlyList<string>? _confirmLines;

    /// <summary>DDL of the plan.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDdl))]
    private string _ddl = string.Empty;

    /// <summary>Schema of the target; empty takes the default.</summary>
    [ObservableProperty]
    private string _targetSchema = string.Empty;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether the message is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    private string? _token;

    /// <summary>Whether the user is being asked to confirm.</summary>
    public bool HasPendingConfirmation => ConfirmLines is not null;

    /// <summary>Whether there is DDL to show.</summary>
    public bool HasDdl => Ddl.Length > 0;

    /// <summary>Whether the plan shows.</summary>
    public bool HasPlan => Plan.Count > 0;

    /// <summary>Whether there are decisions.</summary>
    public bool HasSolutions => Solutions.Count > 0;

    /// <summary>Whether there is an outcome.</summary>
    public bool HasOutcome => Outcome.Count > 0;

    /// <summary>Whether there are units to check.</summary>
    public bool HasLeftovers => Leftovers.Count > 0;

    /// <summary>Whether a failed or not started unit can run again.</summary>
    public bool CanContinueNow => _result is { } r && r.Units.Any(u => u.Status is BatchUnitStatus.Failed or BatchUnitStatus.NotStarted);

    /// <summary>Whether a failure came with a solution.</summary>
    public bool HasSuggestions => _result is { } r && r.Units.Any(u => u.Suggestions?.Count > 0);

    /// <summary>Picks every table.</summary>
    public string SelectAllText => Strings.BatchSelectAll;

    /// <summary>Label of the schema box.</summary>
    public string TargetSchemaLabel => Strings.BatchTargetSchema;

    /// <summary>Title of the table list.</summary>
    public string TablesTitle => Strings.BatchTables;

    /// <summary>Title of the plan.</summary>
    public string PlanTitle => Strings.BatchPlanTitle;

    /// <summary>Title of the decisions.</summary>
    public string SolutionsTitle => Strings.BatchSolutionsTitle;

    /// <summary>Title of the DDL.</summary>
    public string DdlTitle => Strings.BatchDdlTitle;

    /// <summary>Title of the outcome.</summary>
    public string OutcomeTitle => Strings.BatchOutcomeTitle;

    /// <summary>Title of the leftovers.</summary>
    public string LeftoversTitle => Strings.BatchLeftoversTitle;

    /// <summary>Analyse button.</summary>
    public string AnalyzeText => Strings.TransferAnalyze;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.TransferConfirmButton;

    /// <summary>Dismiss button.</summary>
    public string DismissText => Strings.CompareCancelButton;

    /// <summary>Continue button.</summary>
    public string ContinueText => Strings.BatchContinue;

    /// <summary>Apply button.</summary>
    public string ApplySuggestionsText => Strings.BatchApplySuggestions;

    /// <summary>Save button, text.</summary>
    public string SaveTxtText => Strings.BatchSaveTxt;

    /// <summary>Save button, CSV.</summary>
    public string SaveCsvText => Strings.BatchSaveCsv;

    /// <summary>Save button, XLSX.</summary>
    public string SaveXlsxText => Strings.BatchSaveXlsx;

    /// <summary>Column header.</summary>
    public string TableHeader => Strings.BatchColumnTable;

    /// <summary>Column header.</summary>
    public string TargetHeader => Strings.BatchTargetName;

    /// <summary>Column header.</summary>
    public string DetailHeader => Strings.BatchColumnDetail;

    /// <summary>Column header.</summary>
    public string RowsHeader => Strings.BatchColumnRows;

    /// <summary>Column header.</summary>
    public string StateHeader => Strings.BatchColumnState;

    /// <summary>Preselects the tables of a schema, or one table (from the explorer).</summary>
    internal void Preselect(string? schema, string? table)
    {
        foreach (var item in Tables)
        {
            item.IsSelected = (schema is null || item.Table.Schema == schema || item.Table.Schema is null) && (table is null || item.Table.Name == table);
        }

        Refresh();
    }

    // The page clears the list and adds the tables one by one when the source changes.
    private void OnSourceTablesChanged(NotifyCollectionChangedEventArgs change)
    {
        if (change.Action == NotifyCollectionChangedAction.Add)
        {
            foreach (var table in change.NewItems!.OfType<TransferTableItem>())
            {
                var item = new BatchTableItem(table.Table);
                item.PropertyChanged += (_, _) =>
                {
                    Forget();
                    Refresh();
                };
                Tables.Add(item);
            }
        }
        else
        {
            Tables.Clear();
            _done.Clear();
            _dropped.Clear();
        }

        Forget();
        Refresh();
    }

    // A change of choice makes the analysis old.
    private void Forget()
    {
        _token = null;
        ConfirmLines = null;
    }

    private void Refresh()
    {
        AnalyzeCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        DismissCommand.NotifyCanExecuteChanged();
        ContinueCommand.NotifyCanExecuteChanged();
        ApplySuggestionsCommand.NotifyCanExecuteChanged();
        SaveReportCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(HasSolutions));
        OnPropertyChanged(nameof(HasOutcome));
        OnPropertyChanged(nameof(HasLeftovers));
        OnPropertyChanged(nameof(CanContinueNow));
        OnPropertyChanged(nameof(HasSuggestions));
    }

    /// <summary>Picks every table, or none when all are picked.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        var select = !Tables.All(t => t.IsSelected);
        foreach (var item in Tables)
        {
            item.IsSelected = select;
        }
    }

    private BatchTransferRequest? Request()
    {
        if (_page.SourceConnection is not { } source || _page.TargetConnection is not { } target || source == target)
        {
            return null;
        }

        var choices = new List<BatchTableChoice>();
        foreach (var item in Tables)
        {
            var key = (item.Table.Schema, item.Table.Name);
            if (_done.TryGetValue(key, out var name))
            {
                choices.Add(new BatchTableChoice(key.Schema, key.Name, BatchTableAction.AlreadyTransferred, name));
            }
            else if (item.IsSelected)
            {
                choices.Add(new BatchTableChoice(
                    key.Schema,
                    key.Name,
                    item.ActionIndex switch { 1 => BatchTableAction.Create, 2 => BatchTableAction.UseExisting, 3 => BatchTableAction.Ignore, _ => null },
                    string.IsNullOrWhiteSpace(item.TargetName) ? null : item.TargetName.Trim(),
                    item.ExcludedColumns.Count == 0 ? null : [.. item.ExcludedColumns]));
            }
        }

        return new BatchTransferRequest(
            source.Session.SessionId.Value,
            target.Session.SessionId.Value,
            choices,
            string.IsNullOrWhiteSpace(TargetSchema) ? null : TargetSchema.Trim(),
            null,
            _dropped.Count == 0 ? null : [.. _dropped]);
    }

    private bool CanAnalyze() => !Operation.IsRunning && _page.SourceConnection is not null && _page.TargetConnection is not null
        && _page.SourceConnection != _page.TargetConnection && Tables.Any(t => t.IsSelected && t.ActionIndex != 3);

    /// <summary>Analyses the choices; nothing is written.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private Task AnalyzeAsync() => RunAsync(null);

    private bool CanAnswer() => !Operation.IsRunning && ConfirmLines is not null;

    /// <summary>Drops the confirmation.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private void Dismiss()
    {
        Forget();
        ShowStatus(Strings.CompareCancelled, error: false);
    }

    /// <summary>Runs what the user confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private Task ConfirmAsync() => RunAsync(_token);

    private bool CanContinue() => !Operation.IsRunning && CanContinueNow && Tables.Any(t => t.IsSelected && !_done.ContainsKey((t.Table.Schema, t.Table.Name)));

    /// <summary>Analyses again what was undone or not started, for a new confirmation.</summary>
    [RelayCommand(CanExecute = nameof(CanContinue))]
    private Task ContinueAsync() => RunAsync(null);

    private bool CanApply() => !Operation.IsRunning && HasSuggestions;

    /// <summary>Gives up the rules the rows break and analyses again, with one confirmation for all.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplySuggestionsAsync()
    {
        foreach (var rule in _result!.Units.SelectMany(u => u.Suggestions ?? []))
        {
            if (!_dropped.Any(d => d.Schema == rule.Schema && d.Table == rule.Table && d.Kind == rule.Kind && d.Columns.SequenceEqual(rule.Columns)))
            {
                _dropped.Add(rule);
            }
        }

        return RunAsync(null);
    }

    /// <summary>Excludes the column a decision says cannot be copied and analyses again.</summary>
    [RelayCommand]
    private Task ExcludeColumnAsync(BatchSolutionRow row)
    {
        if (row.Column is null || Operation.IsRunning)
        {
            return Task.CompletedTask;
        }

        var table = row.Table[(row.Table.LastIndexOf('.') + 1)..];
        foreach (var item in Tables.Where(t => t.IsSelected && (string.IsNullOrWhiteSpace(t.TargetName) ? t.Table.Name : t.TargetName) == table))
        {
            item.ExcludedColumns.Add(row.Column);
        }

        return RunAsync(null);
    }

    private async Task RunAsync(string? token)
    {
        var request = token is null ? Request() : _analysed! with { ConfirmationToken = token };
        if (request is null)
        {
            return;
        }

        var stage = token is null ? Strings.TransferAnalyzing : Strings.TransferRunning;
        Forget();
        ShowStatus(stage, error: false);
        using var run = Operation.Begin(stage);
        var progress = run.Progress(p => Describe(p, stage));
        var cancel = run.Token;
        var result = await _useCases.RunAsync<IBatchTransferUseCase, Result<BatchTransferReportDto>>(uc => uc.ExecuteAsync(request, progress, cancel));
        if (result.IsFailure)
        {
            ShowStatus(result.IsCancelled ? Strings.TransferCancelled : ErrorTexts.Describe(result.Error!.Code, result.Error.Message), error: !result.IsCancelled);
            await LoadLeftoversAsync();
            Refresh();
            return;
        }

        var report = result.Value;
        ShowPlan(report);
        if (report.Confirmation is { } confirmation)
        {
            _analysed = request with { ConfirmationToken = null };
            _token = confirmation.Token;
            Outcome.Clear();
            _result = null;
            ConfirmLines = Lines(report, confirmation.Production);
            ShowStatus(token is null ? Strings.TransferAskConfirm : Strings.CompareChanged, error: token is not null);
        }
        else if (report.Units.Count == 0)
        {
            ShowStatus(Strings.BatchNothing, error: true);
        }
        else
        {
            ShowOutcome(report);
            await LoadLeftoversAsync();
        }

        Refresh();
    }

    private static (string Stage, string? Detail) Describe(OperationProgress report, string stage)
    {
        var name = report.Message switch
        {
            "analyze" => Strings.TransferAnalyzing,
            "create" => Strings.BatchStageCreate,
            "copy" or "transfer" => Strings.TransferRunning,
            "index" => Strings.BatchStageIndex,
            "undo" => Strings.BatchStageUndo,
            _ => stage,
        };
        var table = report.Stage is "analyze" or "transfer" ? null : report.Stage;
        var detail = report is { Completed: { } done, Total: { } total } ? Strings.Format(Strings.TransferProgress, done, total) : null;
        return (table is null ? name : $"{name} {table}", detail);
    }

    private static string SolutionText(SolutionItem item) =>
        Strings.Format(Strings.Batch(item.Code, Messages.Translate(item.Message)), item.Object, item.Number ?? 0);

    private static string StateText(SolutionState state) => state switch
    {
        SolutionState.Adapted => Strings.BatchStateAdapted,
        SolutionState.NoEquivalent => Strings.BatchStateNotRecreated,
        _ => Strings.BatchStateColumn,
    };

    private void ShowPlan(BatchTransferReportDto report)
    {
        Plan.Clear();
        Solutions.Clear();
        foreach (var table in report.Tables)
        {
            var planned = table.Table;
            var mine = report.Solutions.Count(s => s.Table == planned.Key && s.State == SolutionState.NoEquivalent);
            var action = planned.Action == BatchTableAction.Create ? Strings.BatchActionCreate : Strings.BatchActionUse;
            if (planned.IncludedBy is { } by)
            {
                action = Strings.Format(Strings.BatchIncludedBy, action, by);
            }

            Plan.Add(new BatchRow(
                planned.Source.Name, planned.Key, action, table.SourceRows.ToString(Strings.Culture),
                mine == 0 ? Strings.BatchStateReady : Strings.Format(Strings.BatchStateRulesLeft, mine), mine == 0 ? "Success" : "Warning"));
        }

        foreach (var table in report.Blocked)
        {
            Plan.Add(new BatchRow(table.Source.Name, table.Key, Strings.Batch(table.Blocked!, table.Blocked!), string.Empty, Strings.BatchStateLeftOut, "Failure"));
        }

        foreach (var item in report.Solutions)
        {
            Solutions.Add(new BatchSolutionRow(
                item.Table, StateText(item.State), SolutionText(item), item.Definition,
                item.State == SolutionState.ColumnNotCopied ? item.Object : null, item.State == SolutionState.Adapted ? "Success" : "Warning"));
        }

        Ddl = string.Join(";\n\n", report.Tables.SelectMany(t => t.Statements).Select(s => s.Text));
    }

    private static List<string> Lines(BatchTransferReportDto report, bool production)
    {
        var lines = new List<string>
        {
            Strings.Format(Strings.BatchConfirmTables, report.Tables.Count, report.Tables.Sum(t => t.SourceRows)),
        };
        var missing = report.Solutions.Count(s => s.State == SolutionState.NoEquivalent);
        if (missing > 0)
        {
            lines.Add(Strings.Format(Strings.BatchConfirmRules, missing));
        }

        if (report.Blocked.Count > 0)
        {
            lines.Add(Strings.Format(Strings.BatchConfirmBlocked, string.Join(", ", report.Blocked.Select(b => b.Key))));
        }

        if (report.DroppedOnFailure is { Count: > 0 } drops)
        {
            lines.Add(Strings.Format(Strings.BatchConfirmDrop, string.Join(", ", drops)));
        }

        if (report.Fallbacks is { Count: > 0 } fallbacks)
        {
            lines.Add(Strings.Format(Strings.BatchConfirmFallback, string.Join("; ", fallbacks)));
        }

        lines.Add(report.SnapshotSource ? Strings.BatchSnapshot : Strings.BatchNoSnapshot);
        if (production)
        {
            lines.Add(Strings.TransferSummaryProduction);
        }

        return lines;
    }

    private void ShowOutcome(BatchTransferReportDto report)
    {
        _result = report;
        Outcome.Clear();
        foreach (var unit in report.Units)
        {
            var (state, kind) = unit.Status switch
            {
                BatchUnitStatus.Completed => (Strings.BatchUnitCompleted, "Success"),
                BatchUnitStatus.Failed => (Strings.BatchUnitFailed, "Failure"),
                BatchUnitStatus.NotStarted => (Strings.BatchUnitNotStarted, "Warning"),
                BatchUnitStatus.Incomplete => (Strings.BatchUnitIncomplete, "Failure"),
                _ => (Strings.BatchUnitUnknown, "Failure"),
            };
            var detail = unit.DependsOn is { } needs ? Strings.Format(Strings.BatchDependsOn, needs)
                : unit.ErrorCode is { } code ? ErrorTexts.Describe(code, unit.Message)
                : string.Empty;
            if (unit.UsedFallback)
            {
                detail = (detail + " " + Strings.BatchUsedFallback).Trim();
            }

            if (unit.Suggestions?.Count > 0)
            {
                detail = (detail + " " + Strings.Format(
                    Strings.BatchSuggestion, string.Join("; ", unit.Suggestions.Select(s => $"{s.Table} ({string.Join(", ", s.Columns)})")))).Trim();
            }

            Outcome.Add(new BatchRow(string.Join(", ", unit.Tables), string.Empty, detail, unit.RowsCopied.ToString(Strings.Culture), state, kind));
            if (unit.Status == BatchUnitStatus.Completed)
            {
                foreach (var table in report.Tables.Where(t => unit.Tables.Contains(t.Table.Key)))
                {
                    _done[(table.Table.Source.Schema is null ? null : table.Table.Source.Schema, table.Table.Source.Name)] = table.Table.Target.Name;
                }
            }
        }

        var completed = report.Units.Count(u => u.Status == BatchUnitStatus.Completed);
        var summary = Strings.Format(
            Strings.BatchSummary, completed, report.Units.Count - completed, report.Units.Sum(u => u.RowsCopied), report.Blocked.Count);
        ShowStatus(summary, error: !report.Applied);
        if (report.Applied)
        {
            UserNotices.Post(false, summary);
        }
    }

    private bool CanSave() => !Operation.IsRunning && _files is not null && Outcome.Count > 0;

    /// <summary>Saves the outcome and the decisions as txt, csv or xlsx.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveReportAsync(string extension)
    {
        if (_files is null || await _files.PickReportFileAsync("transfer-report", extension, CancellationToken.None) is not { } path)
        {
            return;
        }

        var rows = Outcome.Select(o => (IReadOnlyList<string>)[o.Table, o.State, o.Rows, o.Detail])
            .Concat(Solutions.Select(s => (IReadOnlyList<string>)[s.Table, s.State, string.Empty, s.Definition is null ? s.Text : $"{s.Text} {s.Definition}"]))
            .ToList();
        var request = new OperationReportRequest(
            path,
            Enum.Parse<OperationReportFormat>(extension, ignoreCase: true),
            [Strings.NavTransfer, Status ?? string.Empty],
            [TableHeader, StateHeader, RowsHeader, DetailHeader],
            rows);
        var saved = await _useCases.RunAsync<IOperationReportUseCase, Result<Unit>>(uc => uc.SaveAsync(request, CancellationToken.None));
        if (saved.IsFailure)
        {
            ShowStatus(Strings.Format(Strings.ImportReportFailed, Messages.Translate(saved.Error!.Message)), error: true);
        }
        else
        {
            ShowStatus(Strings.Format(Strings.ImportReportSaved, path), error: false);
            UserNotices.Post(false, Status);
        }
    }

    /// <summary>Reads the units recorded as possibly incomplete; <paramref name="notify"/> also raises a notice.</summary>
    internal async Task LoadLeftoversAsync(bool notify = false)
    {
        if (Operation.IsRunning && notify)
        {
            return;
        }

        var listed = await _useCases.RunAsync<ITransferLeftoverUseCases, Result<IReadOnlyList<TransferLeftoverDto>>>(uc => uc.ListAsync(CancellationToken.None));
        if (listed.IsFailure)
        {
            return;
        }

        Leftovers.Clear();
        foreach (var unit in listed.Value)
        {
            Leftovers.Add(new BatchLeftoverRow(unit.Id, Strings.Format(
                Strings.BatchLeftover, unit.Connection + (unit.Database is null ? string.Empty : " / " + unit.Database), string.Join(", ", unit.Tables))));
        }

        OnPropertyChanged(nameof(HasLeftovers));
        if (notify && Leftovers.Count > 0)
        {
            UserNotices.Post(true, Strings.BatchLeftoversNotice);
        }
    }

    /// <summary>Forgets a unit the user checked.</summary>
    [RelayCommand]
    private async Task DismissLeftoverAsync(BatchLeftoverRow row)
    {
        await _useCases.RunAsync<ITransferLeftoverUseCases, Result<Unit>>(uc => uc.DismissAsync(row.Id, CancellationToken.None));
        await LoadLeftoversAsync();
    }

    private void ShowStatus(string message, bool error)
    {
        Status = message;
        StatusIsError = error;
        if (error)
        {
            UserNotices.Post(true, message);
        }
    }
}
