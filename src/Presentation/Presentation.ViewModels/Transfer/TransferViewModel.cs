using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Transfer;

/// <summary>A table the user can pick, shown as <c>schema.name</c>.</summary>
public sealed class TransferTableItem(TableRefDto table)
{
    /// <summary>The table.</summary>
    public TableRefDto Table { get; } = table;

    /// <summary>Text shown in the list.</summary>
    public string Label { get; } = table.Schema is null ? table.Name : table.Schema + "." + table.Name;
}

/// <summary>
/// The Transfer page (RF-MDA-044, ADR-MDA-027): copies the rows of a table of one open connection into a table of another one.
/// The first step only analyses (rows to copy, column mapping, impact) and asks for confirmation; the second one copies in one
/// transaction when the target has one, with progress and cancellation.
/// </summary>
public sealed partial class TransferViewModel : PageViewModel
{
    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _workspaces;
    private TransferRequest? _analysed;

    /// <summary>Creates the page.</summary>
    public TransferViewModel(
        IUseCaseRunner useCases, WorkspaceHost workspaces, OperationViewModel? operation = null, Files.IScriptFileService? files = null)
    {
        _useCases = useCases;
        _workspaces = workspaces;
        Operation = operation ?? new OperationViewModel();
        Batch = new BatchTransferViewModel(this, useCases, files);
        Operation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OperationViewModel.IsRunning))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsIdle));
                AnalyzeCommand.NotifyCanExecuteChanged();
                ConfirmCommand.NotifyCanExecuteChanged();
                DismissCommand.NotifyCanExecuteChanged();
            }
        };
    }

    /// <summary>The "several tables" mode (ADR-MDA-073).</summary>
    public BatchTransferViewModel Batch { get; }

    /// <summary>Whether the page shows the "several tables" mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSingleMode))]
    private bool _isBatchMode;

    /// <summary>Whether the page shows the "one table" mode.</summary>
    public bool IsSingleMode
    {
        get => !IsBatchMode;
        set => IsBatchMode = !value;
    }

    /// <summary>Label of the one table mode.</summary>
    public string SingleModeText => Strings.TransferModeSingle;

    /// <summary>Label of the several tables mode.</summary>
    public string BatchModeText => Strings.TransferModeBatch;

    /// <summary>Opens the several tables mode with a session as source and its tables picked.</summary>
    public async Task ShowBatchAsync(SessionWorkspaceViewModel source, string? schema, string? table)
    {
        IsBatchMode = true;
        SourceConnection = source;
        if (TargetConnection == source)
        {
            TargetConnection = Connections.FirstOrDefault(c => c != source);
        }

        await Loading;
        Batch.Preselect(schema, table);
    }

    // The reading of the tables of the source in flight.
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>The analysis or copy that is running, with its Cancel.</summary>
    public OperationViewModel Operation { get; }

    /// <summary>Whether something is running.</summary>
    public bool IsBusy => Operation.IsRunning;

    /// <inheritdoc />
    public override string Title => Strings.NavTransfer;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => _workspaces.Workspaces;

    /// <summary>Tables of the source connection.</summary>
    public ObservableCollection<TransferTableItem> SourceTables { get; } = [];

    /// <summary>Tables of the target connection.</summary>
    public ObservableCollection<TransferTableItem> TargetTables { get; } = [];

    /// <summary>The connection that is read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    private SessionWorkspaceViewModel? _sourceConnection;

    /// <summary>The connection that is written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    private SessionWorkspaceViewModel? _targetConnection;

    /// <summary>The table that is read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    private TransferTableItem? _sourceTable;

    /// <summary>The table that is written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    private TransferTableItem? _targetTable;

    /// <summary>What is waiting for the user's answer: the analysis to confirm.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation), nameof(SummaryLines))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand), nameof(DismissCommand))]
    private TransferReportDto? _pending;

    /// <summary>The analysis of a target that already has rows, while the user may choose what to do with them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasTargetRows), nameof(CanSkip), nameof(CanAppend), nameof(TargetRowsText), nameof(SkipText), nameof(ReplaceText))]
    private TransferAnalysisDto? _existing;

    private TransferExistingRows _mode = TransferExistingRows.SkipExisting;

    /// <summary>Whether the target has rows and the choice shows.</summary>
    public bool HasTargetRows => Existing is not null;

    /// <summary>Whether the target has a key to tell which rows are there.</summary>
    public bool CanSkip => Existing is { KeyColumns.Count: > 0 };

    /// <summary>Whether adding every row is offered: only when no key can be checked.</summary>
    public bool CanAppend => Existing is { KeyColumns.Count: 0 };

    /// <summary>How many rows the target has.</summary>
    public string TargetRowsText => Existing is { } a ? Strings.Format(Strings.TransferTargetRows, a.Target, a.TargetRows) : string.Empty;

    /// <summary>Label of skipping the rows already there.</summary>
    public string SkipText => Strings.Format(Strings.TransferModeSkip, string.Join(", ", Existing?.KeyColumns ?? []));

    /// <summary>Label of emptying the target.</summary>
    public string ReplaceText => Strings.Format(Strings.TransferModeReplace, Existing?.TargetRows ?? 0);

    /// <summary>Label of adding every row.</summary>
    public string AppendText => Strings.TransferModeAppend;

    /// <summary>Only new keys are copied.</summary>
    public bool IsSkip
    {
        get => _mode == TransferExistingRows.SkipExisting;
        set => Choose(value, TransferExistingRows.SkipExisting);
    }

    /// <summary>The target is emptied first.</summary>
    public bool IsReplace
    {
        get => _mode == TransferExistingRows.Replace;
        set => Choose(value, TransferExistingRows.Replace);
    }

    /// <summary>Every row is added.</summary>
    public bool IsAppend
    {
        get => _mode == TransferExistingRows.AppendAll;
        set => Choose(value, TransferExistingRows.AppendAll);
    }

    // Another choice is another operation: it is analysed and confirmed again.
    private void Choose(bool chosen, TransferExistingRows mode)
    {
        if (!chosen || _mode == mode)
        {
            return;
        }

        SetMode(mode);
        Pending = null;
        if (AnalyzeCommand.CanExecute(null))
        {
            AnalyzeCommand.Execute(null);
        }
    }

    private void SetMode(TransferExistingRows mode)
    {
        _mode = mode;
        OnPropertyChanged(nameof(IsSkip));
        OnPropertyChanged(nameof(IsReplace));
        OnPropertyChanged(nameof(IsAppend));
    }

    // Another table or connection: what was analysed and chosen no longer applies.
    private void ForgetAnalysis()
    {
        Pending = null;
        Existing = null;
        SetMode(TransferExistingRows.SkipExisting);
    }

    partial void OnSourceTableChanged(TransferTableItem? value) => ForgetAnalysis();

    partial void OnTargetTableChanged(TransferTableItem? value) => ForgetAnalysis();

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether nothing is running.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether the user is being asked to confirm.</summary>
    public bool HasPendingConfirmation => Pending is not null;

    /// <summary>The impact of the transfer, one line each.</summary>
    public IReadOnlyList<string> SummaryLines => Pending is null ? [] : SummaryOf(Pending.Analysis);

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.TransferIntro;

    /// <summary>Label of the source connection.</summary>
    public string SourceLabel => Strings.TransferSource;

    /// <summary>Label of the target connection.</summary>
    public string TargetLabel => Strings.TransferTarget;

    /// <summary>Label of the source table.</summary>
    public string SourceTableLabel => Strings.TransferSourceTable;

    /// <summary>Label of the target table.</summary>
    public string TargetTableLabel => Strings.TransferTargetTable;

    /// <summary>Analyze button.</summary>
    public string AnalyzeText => Strings.TransferAnalyze;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.TransferConfirmButton;

    /// <summary>Dismiss button.</summary>
    public string DismissText => Strings.CompareCancelButton;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync()
    {
        _ = Batch.LoadLeftoversAsync();
        SourceConnection ??= Connections.FirstOrDefault();
        TargetConnection ??= Connections.FirstOrDefault(c => c != SourceConnection);
        if (Connections.Count < 2)
        {
            ShowStatus(Strings.TransferNeedTwo, error: false);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        if (SourceConnection == workspace)
        {
            SourceConnection = null;
        }

        if (TargetConnection == workspace)
        {
            TargetConnection = null;
        }
    }

    partial void OnSourceConnectionChanged(SessionWorkspaceViewModel? value) => Loading = LoadTablesAsync(value, SourceTables, isSource: true);

    partial void OnTargetConnectionChanged(SessionWorkspaceViewModel? value) => _ = LoadTablesAsync(value, TargetTables, isSource: false);

    private async Task LoadTablesAsync(SessionWorkspaceViewModel? connection, ObservableCollection<TransferTableItem> into, bool isSource)
    {
        into.Clear();
        if (isSource)
        {
            SourceTable = null;
        }
        else
        {
            TargetTable = null;
        }

        ForgetAnalysis();
        if (connection is null)
        {
            return;
        }

        var id = connection.Session.SessionId.Value;
        var tables = await _useCases.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(uc => uc.ExecuteAsync(id, CancellationToken.None));
        if (connection != (isSource ? SourceConnection : TargetConnection))
        {
            return; // Another connection was picked meanwhile: these are not its tables.
        }

        if (tables.IsFailure)
        {
            ShowStatus(ErrorTexts.Describe(tables.Error!.Code, tables.Error.Message), error: true);
            return;
        }

        into.Clear();
        foreach (var table in tables.Value)
        {
            into.Add(new TransferTableItem(table));
        }
    }

    private bool CanAnalyze() => !IsBusy && SourceConnection is not null && TargetConnection is not null && SourceConnection != TargetConnection
        && SourceTable is not null && TargetTable is not null;

    /// <summary>Counts the rows, resolves the mapping and asks for confirmation; nothing is written.</summary>
    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        if (SourceConnection is not { } source || TargetConnection is not { } target || SourceTable is not { } from || TargetTable is not { } to)
        {
            return;
        }

        var request = new TransferRequest(source.Session.SessionId.Value, from.Table.ObjectId, target.Session.SessionId.Value, to.Table.ObjectId)
        {
            ExistingRows = _mode,
        };
        Pending = null;
        ShowStatus(Strings.TransferAnalyzing, error: false);
        using var run = Operation.Begin(Strings.TransferAnalyzing);
        var token = run.Token;
        var result = await _useCases.RunAsync<ITransferTableUseCase, Result<TransferReportDto>>(uc => uc.ExecuteAsync(request, null, token));
        if (result.IsFailure)
        {
            ShowStatus(result.IsCancelled ? Strings.TransferCancelled : ErrorTexts.Describe(result.Error!.Code, result.Error.Message), error: !result.IsCancelled);
            return;
        }

        Existing = result.Value.Analysis.TargetRows > 0 ? result.Value.Analysis : null;
        if (result.Value.Confirmation is null)
        {
            ShowStatus(ErrorTexts.Describe(result.Value.ErrorCode, result.Value.Message), error: true);
            return;
        }

        _analysed = request;
        Pending = result.Value;
        ShowStatus(Strings.TransferAskConfirm, error: false);
    }

    private bool CanAnswer() => !IsBusy && Pending is not null;

    /// <summary>Drops the confirmation; nothing runs.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private void Dismiss()
    {
        Pending = null;
        ShowStatus(Strings.CompareCancelled, error: false);
    }

    /// <summary>Copies the rows the user confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private async Task ConfirmAsync()
    {
        if (Pending?.Confirmation is not { } confirmation || _analysed is not { } analysed)
        {
            return;
        }

        var request = analysed with { ConfirmationToken = confirmation.Token };
        ShowStatus(Strings.TransferRunning, error: false);
        using var run = Operation.Begin(Strings.TransferRunning);
        var progress = run.Progress(p => p.Stage switch
        {
            "keys" => (Strings.TransferReadingKeys, null),
            "emptying" => (Strings.TransferEmptying, null),
            _ => (Strings.TransferRunning, (string?)Strings.Format(Strings.TransferProgress, p.Completed ?? 0, p.Total ?? 0)),
        });
        var token = run.Token;
        var result = await _useCases.RunAsync<ITransferTableUseCase, Result<TransferReportDto>>(uc => uc.ExecuteAsync(request, progress, token));
        Pending = null;
        if (result.IsFailure)
        {
            ShowStatus(result.IsCancelled ? Strings.TransferCancelled : ErrorTexts.Describe(result.Error!.Code, result.Error.Message), error: !result.IsCancelled);
            UserNotices.Post(false, Status);
            return;
        }

        var report = result.Value;
        if (report.Applied)
        {
            var done = report.Analysis.EffectiveMode switch
            {
                TransferExistingRows.SkipExisting => Strings.Format(Strings.TransferDoneSkipped, report.RowsInserted, report.RowsSkipped, report.ElapsedMilliseconds),
                TransferExistingRows.Replace => Strings.Format(Strings.TransferDoneReplaced, report.RowsDeleted, report.RowsInserted, report.ElapsedMilliseconds),
                _ => Strings.Format(Strings.TransferDone, report.RowsInserted, report.ElapsedMilliseconds),
            };
            if (report.ZeroDates > 0)
            {
                done += " " + Strings.Format(Strings.CompareCopyZeroDates, report.ZeroDates);
            }

            ForgetAnalysis();
            ShowStatus(done, error: false);
            UserNotices.Post(false, Status);
        }
        else if (report.Confirmation is not null)
        {
            ShowStatus(Strings.CompareChanged, error: true);
        }
        else if (report is { ErrorCode: "transfer.target_rejected_row", Transactional: true })
        {
            ShowStatus(Strings.Format(Strings.ErrorTransferTargetRejected, report.FailedRow ?? 0, Messages.Translate(report.Message) ?? string.Empty), error: true);
        }
        else
        {
            ShowStatus(
                Strings.Format(
                    report.Transactional ? Strings.TransferFailedRolledBack : Strings.TransferFailedPartial,
                    report.FailedRow ?? 0, report.RowsInserted, Messages.Translate(report.Message) ?? report.ErrorCode ?? string.Empty),
                error: true);
        }
    }

    private static List<string> SummaryOf(TransferAnalysisDto analysis)
    {
        var lines = new List<string>
        {
            Strings.Format(Strings.TransferSummaryRows, analysis.SourceRows, analysis.Source, analysis.Target),
            Strings.Format(Strings.TransferSummaryMapping, string.Join(", ", analysis.Mapping.Select(m => m.SourceColumn == m.TargetColumn ? m.SourceColumn : $"{m.SourceColumn} → {m.TargetColumn}"))),
            analysis.Transactional ? Strings.TransferSummaryTransaction : Strings.TransferSummaryNoTransaction,
        };
        if (analysis.UnmappedTargetColumns.Count > 0)
        {
            lines.Add(Strings.Format(Strings.TransferSummaryUnmappedTarget, string.Join(", ", analysis.UnmappedTargetColumns)));
        }

        if (analysis.UnmappedSourceColumns.Count > 0)
        {
            lines.Add(Strings.Format(Strings.TransferSummaryUnmappedSource, string.Join(", ", analysis.UnmappedSourceColumns)));
        }

        if (analysis.TargetRows > 0)
        {
            var key = string.Join(", ", analysis.KeyColumns);
            lines.Add(analysis.EffectiveMode switch
            {
                TransferExistingRows.SkipExisting => Strings.Format(Strings.TransferSummarySkip, key),
                TransferExistingRows.Replace => Strings.Format(Strings.TransferSummaryReplace, analysis.TargetRows, analysis.Target),
                _ => Strings.TransferSummaryAppend,
            });
        }

        if (analysis.Production)
        {
            lines.Add(Strings.TransferSummaryProduction);
        }

        return lines;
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
