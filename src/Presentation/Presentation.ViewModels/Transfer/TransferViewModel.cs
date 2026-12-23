using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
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
public sealed partial class TransferViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private CancellationTokenSource? _cts;
    private TransferRequest? _analysed;

    /// <inheritdoc />
    public override string Title => Strings.NavTransfer;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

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

    /// <summary>Whether something is running.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ConfirmCommand), nameof(CancelRunCommand))]
    private bool _isBusy;

    /// <summary>What is waiting for the user's answer: the analysis to confirm.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation), nameof(SummaryLines))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand), nameof(DismissCommand))]
    private TransferReportDto? _pending;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Progress of the run.</summary>
    [ObservableProperty]
    private string? _progressText;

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

    /// <summary>Cancel-the-run button.</summary>
    public string CancelRunText => Strings.TransferCancelRun;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync()
    {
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

    partial void OnSourceConnectionChanged(SessionWorkspaceViewModel? value) => _ = LoadTablesAsync(value, SourceTables, isSource: true);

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

        Pending = null;
        if (connection is null)
        {
            return;
        }

        var id = connection.Session.SessionId.Value;
        var tables = await useCases.RunAsync<IListTablesUseCase, Result<IReadOnlyList<TableRefDto>>>(uc => uc.ExecuteAsync(id, CancellationToken.None));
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

        var request = new TransferRequest(source.Session.SessionId.Value, from.Table.ObjectId, target.Session.SessionId.Value, to.Table.ObjectId);
        IsBusy = true;
        Pending = null;
        ShowStatus(Strings.TransferAnalyzing, error: false);
        try
        {
            var result = await useCases.RunAsync<ITransferTableUseCase, Result<TransferReportDto>>(uc => uc.ExecuteAsync(request, null, CancellationToken.None));
            if (result.IsFailure)
            {
                ShowStatus(ErrorTexts.Describe(result.Error!.Code, result.Error.Message), error: true);
                return;
            }

            if (result.Value.Confirmation is null)
            {
                ShowStatus(result.Value.Message ?? result.Value.ErrorCode ?? string.Empty, error: true);
                return;
            }

            _analysed = request;
            Pending = result.Value;
            ShowStatus(Strings.TransferAskConfirm, error: false);
        }
        finally
        {
            IsBusy = false;
        }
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
        using var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        ProgressText = null;
        ShowStatus(Strings.TransferRunning, error: false);
        var progress = new Progress<OperationProgress>(p =>
            ProgressText = Strings.Format(Strings.TransferProgress, p.Completed ?? 0, p.Total ?? 0));
        try
        {
            var result = await useCases.RunAsync<ITransferTableUseCase, Result<TransferReportDto>>(uc => uc.ExecuteAsync(request, progress, cts.Token));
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
                ShowStatus(Strings.Format(Strings.TransferDone, report.RowsInserted, report.ElapsedMilliseconds), error: false);
                UserNotices.Post(false, Status);
            }
            else if (report.Confirmation is not null)
            {
                ShowStatus(Strings.CompareChanged, error: true);
            }
            else
            {
                ShowStatus(
                    Strings.Format(
                        report.Transactional ? Strings.TransferFailedRolledBack : Strings.TransferFailedPartial,
                        report.FailedRow ?? 0, report.RowsInserted, report.Message ?? report.ErrorCode ?? string.Empty),
                    error: true);
            }
        }
        finally
        {
            _cts = null;
            IsBusy = false;
            ProgressText = null;
        }
    }

    private bool CanCancelRun() => IsBusy && _cts is not null;

    /// <summary>Cancels the run; the transaction is undone.</summary>
    [RelayCommand(CanExecute = nameof(CanCancelRun))]
    private void CancelRun() => _cts?.Cancel();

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
