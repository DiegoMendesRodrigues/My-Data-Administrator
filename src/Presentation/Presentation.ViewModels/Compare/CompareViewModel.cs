using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
using MyDataAdministrator.Application.Contracts.Transfer;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Compare;

/// <summary>A structure that can be compared: an open connection (read when comparing) or a model file already loaded.</summary>
public sealed class CompareSource
{
    /// <summary>Creates a source taken from an open connection.</summary>
    /// <param name="workspace">The workspace of the connection.</param>
    public CompareSource(SessionWorkspaceViewModel workspace)
    {
        Workspace = workspace;
        Label = workspace.Title;
    }

    /// <summary>Creates a source taken from a model file.</summary>
    /// <param name="fileName">Name of the file.</param>
    /// <param name="snapshot">The structure in the file.</param>
    public CompareSource(string fileName, SchemaSnapshot snapshot)
    {
        Snapshot = snapshot;
        Label = fileName;
    }

    /// <summary>Text shown in the list.</summary>
    public string Label { get; }

    /// <summary>The connection, when the source is one.</summary>
    public SessionWorkspaceViewModel? Workspace { get; }

    /// <summary>The structure, when the source is a model file.</summary>
    public SchemaSnapshot? Snapshot { get; }
}

/// <summary>One result of the comparison and how much attention it asks for.</summary>
public sealed class CompareLineViewModel(string text, CompareSeverity severity) : ViewModelBase
{
    /// <summary>What was found.</summary>
    public string Text { get; } = text;

    /// <summary>Red, orange or green.</summary>
    public CompareSeverity Severity { get; } = severity;

    /// <summary>Name of the severity, for the tooltip, screen readers and the exported files.</summary>
    public string SeverityText => Severity switch
    {
        CompareSeverity.Severe => Strings.CompareSeveritySevere,
        CompareSeverity.Medium => Strings.CompareSeverityMedium,
        _ => Strings.CompareSeverityNotice,
    };

    /// <summary>Whether the red icon shows.</summary>
    public bool IsSevere => Severity == CompareSeverity.Severe;

    /// <summary>Whether the orange icon shows.</summary>
    public bool IsMedium => Severity == CompareSeverity.Medium;

    /// <summary>Whether the green icon shows.</summary>
    public bool IsNotice => Severity == CompareSeverity.Notice;
}

/// <summary>How far the copy of a table went.</summary>
public enum CopyStage
{
    /// <summary>Analysed, still to be copied.</summary>
    Planned,

    /// <summary>The rows are in the target.</summary>
    Copied,

    /// <summary>The copy ended without this table: nothing of it was written or kept.</summary>
    NotCopied,

    /// <summary>The table that made the copy fail.</summary>
    Failed,
}

/// <summary>One line of the summary of the copy.</summary>
public sealed class CopySummaryRow(CopyTableSummary table, CopyStage stage, bool replace) : ViewModelBase
{
    /// <summary>Table name.</summary>
    public string Table { get; } = table.Table;

    /// <summary>Rows in the source.</summary>
    public long SourceRows { get; } = table.SourceRows;

    /// <summary>Rows the target had before the copy.</summary>
    public long TargetRows { get; } = table.TargetRows;

    /// <summary>Rows written by the copy.</summary>
    public long RowsCopied { get; } = table.RowsCopied;

    /// <summary>What happened, or will happen.</summary>
    public string State { get; } = (stage, replace && table.TargetRows > 0) switch
    {
        _ when table.Skipped => Strings.CompareSummarySkipped,
        (CopyStage.Copied, true) => Strings.CompareSummaryReplaced,
        (CopyStage.Copied, false) => Strings.CompareSummaryCopied,
        (CopyStage.NotCopied, _) => Strings.CompareSummaryNotCopied,
        (CopyStage.Failed, _) => Strings.CompareSummaryFailed,
        (_, true) => Strings.CompareSummaryToReplace,
        _ => Strings.CompareSummaryToCopy,
    };
}

/// <summary>One group of results: its title and the lines under it.</summary>
public sealed class CompareGroupViewModel(string title, IEnumerable<CompareLineViewModel> lines) : ViewModelBase
{
    /// <summary>Title with the count.</summary>
    public string Title { get; } = title;

    /// <summary>The lines.</summary>
    public ObservableCollection<CompareLineViewModel> Lines { get; } = [.. lines];
}

/// <summary>
/// The Compare page (RF-MDA-042, ADR-MDA-026): compares the structure wanted (a model file or another connection) with the one now
/// and shows the differences, what is incompatible, what cannot be verified and the proposed script. It never changes a database.
/// </summary>
public sealed partial class CompareViewModel(
    IUseCaseRunner useCases,
    WorkspaceHost workspaces,
    ISchemaModelSerializer serializer,
    IModelFileService files) : PageViewModel
{
    /// <inheritdoc />
    public override string Title => Strings.NavCompare;

    /// <summary>Connections and files that can be picked for either side.</summary>
    public ObservableCollection<CompareSource> Sources { get; } = [];

    /// <summary>The structure to reach.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    private CompareSource? _desired;

    /// <summary>The structure now; the script is written in its dialect.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    private CompareSource? _current;

    /// <summary>Whether a comparison is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand), nameof(OpenDesiredCommand), nameof(OpenCurrentCommand), nameof(ApplyCommand), nameof(ConfirmApplyCommand))]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value) => CopyDataCommand.NotifyCanExecuteChanged();

    partial void OnDesiredChanged(CompareSource? value) => ForgetChoice();

    partial void OnCurrentChanged(CompareSource? value) => ForgetChoice();

    // Every pair of connections starts with the default; deleting rows is still listed and confirmed.
    private void ForgetChoice()
    {
        ReplaceTarget = true;
        ForgetCopy();
    }

    /// <summary>The copy of the data the user is asked to confirm; null when nothing waits for an answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingCopy), nameof(PendingCopyText))]
    [NotifyCanExecuteChangedFor(nameof(CopyDataCommand), nameof(ConfirmCopyCommand), nameof(CancelCopyCommand))]
    private CopyDatabaseReportDto? _pendingCopy;

    /// <summary>Whether rows are being copied, which can be stopped.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCopyCommand))]
    private bool _isCopying;

    /// <summary>Whether the copy empties the target tables that have rows, instead of leaving them as they are.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingText))]
    private bool _replaceTarget = true;

    partial void OnReplaceTargetChanged(bool value) => ForgetCopy();

    /// <summary>Whether the list of past synchronizations shows; it starts minimized.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HistoryToggleText))]
    private bool _isHistoryExpanded;

    /// <summary>What the button of the history does now.</summary>
    public string HistoryToggleText => IsHistoryExpanded ? Strings.PanelMinimize : Strings.PanelMaximize;

    [RelayCommand]
    private void ToggleHistory() => IsHistoryExpanded = !IsHistoryExpanded;

    /// <summary>Whether tables that only the current structure has stay, instead of being dropped.</summary>
    [ObservableProperty]
    private bool _keepExtraTables = true;

    /// <summary>Label of the option.</summary>
    public string KeepExtraText => Strings.CompareKeepExtraTables;

    // The script on screen answers to the option: a comparison already shown is made again.
    partial void OnKeepExtraTablesChanged(bool value)
    {
        Pending = null;
        ApplyCommand.NotifyCanExecuteChanged();
        if (_comparedSource is not null && _comparedSource == Desired && CompareCommand.CanExecute(null))
        {
            CompareCommand.Execute(null);
        }
    }

    /// <summary>Whether both sides are connections, so that there are rows to replace.</summary>
    public bool ShowReplaceOption => Desired?.Workspace is not null && Current?.Workspace is not null && Desired != Current;

    /// <summary>Label of the option.</summary>
    public string ReplaceText => Strings.CompareReplaceTarget;

    /// <summary>What happens, or happened, to each table of the copy.</summary>
    public ObservableCollection<CopySummaryRow> Summary { get; } = [];

    /// <summary>Whether the summary shows.</summary>
    public bool HasSummary => Summary.Count > 0;

    /// <summary>Column title.</summary>
    public string SummaryTableText => Strings.CompareSummaryTable;

    /// <summary>Column title.</summary>
    public string SummarySourceText => Strings.CompareSummarySource;

    /// <summary>Column title.</summary>
    public string SummaryTargetText => Strings.CompareSummaryTarget;

    /// <summary>Column title.</summary>
    public string SummaryCopiedText => Strings.CompareSummaryWritten;

    /// <summary>Column title.</summary>
    public string SummaryStateText => Strings.CompareSummaryState;

    private void ShowSummary(CopyDatabaseReportDto report, CopyStage stage, bool replace, string? failedTable = null)
    {
        Summary.Clear();
        foreach (var table in report.Details)
        {
            Summary.Add(new CopySummaryRow(table, table.Table == failedTable ? CopyStage.Failed : stage, replace));
        }

        OnPropertyChanged(nameof(HasSummary));
    }

    private static List<CopyTableSummary> Emptied(CopyDatabaseReportDto report) =>
        [.. report.Details.Where(d => !d.Skipped && d.TargetRows > 0)];

    private static readonly TimeSpan AnalysisLimit = TimeSpan.FromMinutes(3);

    private CancellationTokenSource? _copyCancellation;

    // Tells the Stop button from the time limit of the analysis.
    private bool _stopAsked;

    /// <summary>Whether the user is being asked to confirm the copy.</summary>
    public bool HasPendingCopy => PendingCopy is not null;

    /// <summary>What the confirmation of the copy says.</summary>
    public string PendingCopyText => PendingCopy is null
        ? string.Empty
        : (Emptied(PendingCopy) is { Count: > 0 } emptied
                ? Strings.Format(Strings.CompareCopyWillDelete, Current?.Label ?? string.Empty, string.Join(", ", emptied.Select(d => $"{d.Table} ({d.TargetRows})"))) + " "
                : string.Empty)
            + Strings.Format(Strings.CompareCopyConfirm, PendingCopy.SourceRows, PendingCopy.Tables, Desired?.Label ?? string.Empty, Current?.Label ?? string.Empty);

    /// <summary>Copy data button.</summary>
    public string CopyDataText => Strings.CompareCopyData;

    /// <summary>Stop button of the copy.</summary>
    public string StopCopyText => Strings.CompareCopyStop;

    private void ForgetCopy()
    {
        PendingCopy = null;
        Summary.Clear();
        OnPropertyChanged(nameof(HasSummary));
        OnPropertyChanged(nameof(ShowReplaceOption));
        CopyDataCommand.NotifyCanExecuteChanged();
    }

    private bool CanCopyData() => !IsBusy && PendingCopy is null && Desired?.Workspace is not null && Current?.Workspace is not null && Desired != Current;

    /// <summary>Analyses the copy of the rows of the desired connection into the current one and asks to confirm it.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyData))]
    private Task CopyDataAsync() => OfferCopyAsync(afterApply: false);

    // Analyses the copy and, when nothing has to be asked, runs it. Every way out leaves a result in the status line.
    private async Task OfferCopyAsync(bool afterApply)
    {
        if (Desired?.Workspace is not { } source || Current?.Workspace is not { } target || source == target)
        {
            return;
        }

        // The page may change while the servers answer: the copy is the one that was asked for.
        var request = new CopyDatabaseRequest(source.Session.SessionId.Value, target.Session.SessionId.Value, ReplaceTarget: ReplaceTarget);
        var applied = afterApply ? Status : null;
        if (await AnalyseCopyAsync(request, applied) is { } agreed)
        {
            await RunCopyAsync(request, agreed, applied);
        }
    }

    // Returns the analysis when the copy can go on without another question; otherwise the status already says what happened.
    private async Task<CopyDatabaseReportDto?> AnalyseCopyAsync(CopyDatabaseRequest request, string? applied)
    {
        // The analysis asks both servers about every table: it says where it is, can be stopped and never runs forever.
        IsBusy = true;
        IsCopying = true;
        using var cancellation = new CancellationTokenSource(AnalysisLimit);
        _copyCancellation = cancellation;
        _stopAsked = false;
        var lead = LeadOf(applied);
        ShowStatus(Strings.CompareCopyAnalysing, error: false);
        // A report queued before the answer may only arrive after it: it must not write over the result.
        var finished = false;
        var progress = new Progress<OperationProgress>(p =>
        {
            if (!finished)
            {
                ShowAnalysis(p);
            }
        });
        try
        {
            var analysis = await useCases.RunAsync<ICopyDatabaseUseCase, Result<CopyDatabaseReportDto>>(uc => uc.ExecuteAsync(request, progress, cancellation.Token));
            finished = true;
            if (analysis.IsCancelled)
            {
                ShowStatus(
                    lead + (_stopAsked ? Strings.CompareCopyAnalysisStopped : Strings.Format(Strings.CompareCopyAnalysisTimeout, (int)AnalysisLimit.TotalMinutes)),
                    error: true);
                return null;
            }

            if (analysis.IsFailure)
            {
                ShowStatus(lead + Strings.Format(Strings.CompareCopyNotDone, analysis.Error!.Message), error: true);
                return null;
            }

            var report = analysis.Value;
            ShowSummary(report, CopyStage.Planned, request.ReplaceTarget);
            if (report.Confirmation is null)
            {
                ShowStatus(lead + Strings.CompareCopyAllHaveRows, error: true);
                return null;
            }

            var deletes = Emptied(report).Count > 0;
            if (report.SourceRows == 0 && !deletes)
            {
                ShowSuccess(lead + Strings.CompareCopyNoRows, applied);
                return null;
            }

            if (applied is not null && !deletes)
            {
                // The user already agreed to bring the rows when the synchronization was confirmed.
                return report;
            }

            // Nothing is deleted before the user has seen which rows go away.
            PendingCopy = report;
            ShowStatus(lead + Strings.CompareCopyAsk, error: false);
            return null;
        }
        finally
        {
            finished = true;
            _copyCancellation = null;
            IsCopying = false;
            IsBusy = false;
        }
    }

    private static string LeadOf(string? applied) => applied is null ? string.Empty : applied + " ";

    private void ShowAnalysis(OperationProgress p)
    {
        if (p.Message is not null && p.Total > 0)
        {
            ShowStatus(Strings.Format(Strings.CompareCopyAnalysingTable, p.Stage, p.Completed ?? 0, p.Total ?? 0), error: false);
        }
    }

    // After a synchronization its own handler announces the whole result, once.
    private void ShowSuccess(string message, string? applied)
    {
        ShowStatus(message, error: false);
        if (applied is null)
        {
            UserNotices.Post(false, message);
        }
    }

    private bool CanAnswerCopy() => !IsBusy && PendingCopy is not null;

    /// <summary>Drops the copy; no row is written.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerCopy))]
    private void CancelCopy()
    {
        if (PendingCopy is { } pending)
        {
            ShowSummary(pending, CopyStage.NotCopied, ReplaceTarget);
        }

        PendingCopy = null;
        ShowStatus(Strings.CompareCopyCancelled, error: false);
    }

    /// <summary>Stops a copy that is running; the target stays as it was.</summary>
    [RelayCommand(CanExecute = nameof(IsCopying))]
    private void StopCopy()
    {
        _stopAsked = true;
        _copyCancellation?.Cancel();
    }

    /// <summary>Copies the rows the user confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerCopy))]
    private Task ConfirmCopyAsync() =>
        PendingCopy is { } pending && Desired?.Workspace is { } source && Current?.Workspace is { } target
            ? RunCopyAsync(new CopyDatabaseRequest(source.Session.SessionId.Value, target.Session.SessionId.Value, ReplaceTarget: ReplaceTarget), pending, null)
            : Task.CompletedTask;

    // Copies what was analysed; after a synchronization, "applied" is its result, kept in front of the one of the copy.
    private async Task RunCopyAsync(CopyDatabaseRequest request, CopyDatabaseReportDto analysis, string? applied)
    {
        var lead = LeadOf(applied);
        PendingCopy = null;
        IsBusy = true;
        IsCopying = true;
        using var cancellation = new CancellationTokenSource();
        _copyCancellation = cancellation;
        ShowStatus(Strings.CompareCopying, error: false);
        var finished = false;
        var progress = new Progress<OperationProgress>(p =>
        {
            if (finished)
            {
                return;
            }

            // The tables are counted again before anything is written, which takes as long as the analysis did.
            ShowAnalysis(p);
            if (p.Message is null && p.Total is { } total && p.Stage != "transfer")
            {
                ShowStatus(Strings.Format(Strings.CompareCopyProgress, p.Stage, p.Completed ?? 0, total), error: false);
            }
        });
        try
        {
            var confirmed = request with { ConfirmationToken = analysis.Confirmation?.Token };
            var result = await useCases.RunAsync<ICopyDatabaseUseCase, Result<CopyDatabaseReportDto>>(uc => uc.ExecuteAsync(confirmed, progress, cancellation.Token));
            finished = true;
            if (result.IsFailure)
            {
                ShowSummary(analysis, CopyStage.NotCopied, request.ReplaceTarget);
                ShowStatus(
                    lead + (result.IsCancelled ? Strings.CompareCopyCancelled : Strings.Format(Strings.CompareCopyNotDone, result.Error!.Message)),
                    error: true);
                return;
            }

            var report = result.Value;
            ShowSummary(
                report.Details.Count > 0 ? report : analysis, report.Applied ? CopyStage.Copied : CopyStage.NotCopied, request.ReplaceTarget, report.FailedTable);
            if (report.Applied)
            {
                ShowSuccess(
                    lead + Strings.Format(Strings.CompareCopyDone, report.RowsCopied, report.Tables)
                    + (report.ZeroDates > 0 ? " " + Strings.Format(Strings.CompareCopyZeroDates, report.ZeroDates) : string.Empty)
                    + (report.SkippedTables.Count > 0 ? " " + Strings.Format(Strings.CompareCopySkipped, string.Join(", ", report.SkippedTables)) : string.Empty),
                    applied);
            }
            else if (report.Confirmation is not null)
            {
                ShowStatus(lead + Strings.CompareCopyChanged, error: true);
            }
            else
            {
                var reason = report.Message ?? report.ErrorCode ?? string.Empty;
                ShowStatus(
                    lead + (report.FailedTable is { } failed
                        ? Strings.Format(Strings.CompareCopyFailed, failed, reason)
                        : Strings.Format(Strings.CompareCopyNotDone, reason)),
                    error: true);
            }
        }
        finally
        {
            finished = true;
            _copyCancellation = null;
            IsCopying = false;
            IsBusy = false;
        }
    }

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Differences, incompatibilities and what cannot be verified, each as a group.</summary>
    public ObservableCollection<CompareGroupViewModel> Groups { get; } = [];

    /// <summary>The proposed script (a preview; it is never run).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScript))]
    private string _scriptText = string.Empty;

    /// <summary>Warnings of the script.</summary>
    public ObservableCollection<string> ScriptNotes { get; } = [];

    /// <summary>The structure the last comparison wanted, to synchronize the current database with.</summary>
    private SchemaSnapshot? _lastDesired;

    private CompareSource? _comparedSource;

    /// <summary>The preview the user is asked to confirm; null when nothing waits for an answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingConfirmation), nameof(PendingText))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmApplyCommand), nameof(CancelApplyCommand))]
    private SyncPreviewDto? _pending;

    /// <summary>Past runs of synchronizations, newest first.</summary>
    public ObservableCollection<string> History { get; } = [];

    /// <summary>Whether there is a history to show.</summary>
    public bool HasHistory => History.Count > 0;

    /// <summary>Whether the user is being asked to confirm a synchronization.</summary>
    public bool HasPendingConfirmation => Pending is not null;

    /// <summary>What the confirmation says: how many steps, how many destroy something, where.</summary>
    public string PendingText => Pending is null
        ? string.Empty
        : Strings.Format(
            Pending.Production ? Strings.CompareConfirmProduction : Strings.CompareConfirm,
            Pending.Plan.Script.Statements.Count, Pending.Plan.Script.Statements.Count(s => s.Destructive), Current?.Label ?? string.Empty)
            + (CopiesAfterApply ? " " + Strings.Format(ReplaceTarget ? Strings.CompareConfirmWithReplace : Strings.CompareConfirmWithData, Desired!.Label) : string.Empty);

    // A connection has rows to bring; a model file does not.
    private bool CopiesAfterApply => Desired == _comparedSource && Desired?.Workspace is not null && Current?.Workspace is not null && Desired != Current;

    /// <summary>Apply button.</summary>
    public string ApplyText => Strings.CompareApply;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.CompareConfirmButton;

    /// <summary>Cancel button.</summary>
    public string CancelText => Strings.CompareCancelButton;

    /// <summary>Title of the history.</summary>
    public string HistoryText => Strings.CompareHistory;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether a script is showing.</summary>
    public bool HasScript => ScriptText.Length > 0;

    /// <summary>Whether there are groups to show.</summary>
    public bool HasGroups => Groups.Count > 0;

    /// <summary>Whether the script has notes.</summary>
    public bool HasScriptNotes => ScriptNotes.Count > 0;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.CompareIntro;

    /// <summary>Label of the desired side.</summary>
    public string DesiredLabel => Strings.CompareDesired;

    /// <summary>Label of the current side.</summary>
    public string CurrentLabel => Strings.CompareCurrent;

    /// <summary>Button that opens a model file.</summary>
    public string OpenModelText => Strings.CompareOpenModel;

    /// <summary>Compare button.</summary>
    public string CompareText => Strings.CompareRun;

    /// <summary>Title of the script.</summary>
    public string ScriptTitle => Strings.CompareScriptTitle;

    /// <summary>Title of the script notes.</summary>
    public string ScriptNotesText => Strings.ModelScriptNotes;

    /// <summary>Accessible name of the results list.</summary>
    public string ResultsText => Strings.CompareResults;

    /// <inheritdoc />
    public override Task OnNavigatedToAsync()
    {
        foreach (var workspace in workspaces.Workspaces.Where(w => Sources.All(s => s.Workspace != w)))
        {
            Sources.Add(new CompareSource(workspace));
        }

        if (Sources.Count == 0 && Groups.Count == 0)
        {
            ShowStatus(Strings.CompareNoSource, error: false);
        }

        return LoadHistoryAsync();
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        // Connections come and go; the files already loaded stay.
        foreach (var gone in Sources.Where(s => s.Workspace == workspace).ToList())
        {
            Sources.Remove(gone);
            Desired = Desired == gone ? null : Desired;
            Current = Current == gone ? null : Current;
        }
    }

    private async Task LoadHistoryAsync()
    {
        var runs = await useCases.RunAsync<IMigrationHistoryUseCases, Result<IReadOnlyList<MigrationRunDto>>>(uc => uc.ListAsync(null, 20, CancellationToken.None));
        History.Clear();
        if (runs.IsSuccess)
        {
            foreach (var run in runs.Value)
            {
                History.Add(Strings.Format(
                    Strings.CompareHistoryLine, run.StartedAtUtc.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture),
                    StatusText(run.Status), run.StepsApplied, run.StepsTotal));
            }
        }

        OnPropertyChanged(nameof(HasHistory));
    }

    private static string StatusText(Domain.Migration.MigrationStatus status) => status switch
    {
        Domain.Migration.MigrationStatus.Applied => Strings.MigrationApplied,
        Domain.Migration.MigrationStatus.PartiallyApplied => Strings.MigrationPartiallyApplied,
        Domain.Migration.MigrationStatus.RolledBack => Strings.MigrationRolledBack,
        Domain.Migration.MigrationStatus.Cancelled => Strings.MigrationCancelled,
        _ => Strings.MigrationFailed,
    };

    private bool CanApply() => !IsBusy && Pending is null && _lastDesired is not null && Current?.Workspace is not null && HasScript && !_lastBlocking;

    private bool _lastBlocking;

    /// <summary>Asks for the preview of the synchronization of the current connection with the structure compared.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (_lastDesired is not { } desired || Current?.Workspace is not { } workspace)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var request = new SyncRequest(workspace.Session.SessionId.Value, desired, KeepExtraTables: KeepExtraTables);
            var preview = await useCases.RunAsync<IPreviewSyncUseCase, Result<SyncPreviewDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
            if (preview.IsFailure)
            {
                ShowStatus(preview.Error!.Message, error: true);
                return;
            }

            if (preview.Value.Blocked is { } blocked)
            {
                ShowStatus(blocked == "sync.read_only" ? Strings.CompareReadOnly : Strings.CompareIncompatible, error: true);
                return;
            }

            if (preview.Value.Confirmation is null)
            {
                ShowStatus(Strings.CompareNoChanges, error: false);
                return;
            }

            Pending = preview.Value;
            ShowStatus(Strings.CompareAskConfirm, error: false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanAnswer() => !IsBusy && Pending is not null;

    /// <summary>Drops the confirmation; nothing runs.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private void CancelApply()
    {
        Pending = null;
        ShowStatus(Strings.CompareCancelled, error: false);
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Runs the synchronization the user confirmed.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswer))]
    private async Task ConfirmApplyAsync()
    {
        if (Pending?.Confirmation is not { } confirmation || _lastDesired is not { } desired || Current?.Workspace is not { } workspace)
        {
            return;
        }

        IsBusy = true;
        ShowStatus(Strings.CompareApplying, error: false);
        try
        {
            var request = new SyncRequest(workspace.Session.SessionId.Value, desired, confirmation.Token, KeepExtraTables);
            var result = await useCases.RunAsync<IExecuteSyncUseCase, Result<SyncResultDto>>(uc => uc.ExecuteAsync(request, CancellationToken.None));
            Pending = null;
            if (result.IsFailure)
            {
                ShowStatus(result.IsCancelled ? Strings.CompareCancelled : result.Error!.Message, error: !result.IsCancelled);
                return;
            }

            var sync = result.Value;
            switch (sync.Status)
            {
                case SyncStatus.Applied:
                    ShowStatus(Strings.Format(Strings.CompareApplied, sync.StepsApplied), error: false);
                    break;
                case SyncStatus.NothingToDo:
                    ShowStatus(Strings.CompareNoChanges, error: false);
                    break;
                case SyncStatus.ConfirmationRequired:
                    ShowStatus(Strings.CompareChanged, error: true);
                    break;
                case SyncStatus.RolledBack:
                    ShowStatus(Strings.Format(Strings.CompareRolledBack, sync.FailedStep ?? 0, sync.Message ?? sync.ErrorCode ?? string.Empty), error: true);
                    break;
                case SyncStatus.PartiallyApplied:
                    ShowStatus(Strings.Format(Strings.ComparePartial, sync.StepsApplied, sync.StepsTotal, sync.FailedStep ?? 0, sync.Message ?? sync.ErrorCode ?? string.Empty), error: true);
                    break;
                default:
                    ShowStatus(Strings.Format(Strings.CompareFailedFirst, sync.Message ?? sync.ErrorCode ?? string.Empty), error: true);
                    break;
            }

            await LoadHistoryAsync();
            if (sync.Status is SyncStatus.Applied or SyncStatus.NothingToDo)
            {
                IsBusy = false;
                if (CopiesAfterApply)
                {
                    await OfferCopyAsync(afterApply: true);
                }

                // The notice says the work is over, so it waits for the rows that follow the structure; a failure has its own, and
                // a copy that waits for an answer is not a success yet.
                if (!StatusIsError && PendingCopy is null)
                {
                    UserNotices.Post(false, Status);
                }
            }
        }
        finally
        {
            IsBusy = false;
            ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanCompare() => !IsBusy && Desired is not null && Current is not null;

    private bool CanOpen() => !IsBusy;

    /// <summary>Opens a model file and picks it as the desired structure.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenDesiredAsync() => Desired = await LoadFileAsync() ?? Desired;

    /// <summary>Opens a model file and picks it as the current structure.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenCurrentAsync() => Current = await LoadFileAsync() ?? Current;

    private async Task<CompareSource?> LoadFileAsync()
    {
        var path = await files.PickOpenPathAsync(CancellationToken.None);
        if (path is null)
        {
            return null;
        }

        var text = await files.ReadAsync(path, CancellationToken.None);
        var model = text.IsFailure ? Result<SchemaSnapshot>.Failure(text.Error!) : serializer.Deserialize(text.Value);
        if (model.IsFailure)
        {
            ShowStatus(model.Error!.Message, error: true);
            return null;
        }

        var source = new CompareSource(Path.GetFileName(path), model.Value);
        Sources.Add(source);
        return source;
    }

    /// <summary>Reads both structures and compares them.</summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private async Task CompareAsync()
    {
        if (Desired is not { } desiredSource || Current is not { } currentSource)
        {
            return;
        }

        IsBusy = true;
        ShowStatus(Strings.CompareReading, error: false);
        try
        {
            var desired = await ResolveAsync(desiredSource);
            if (desired.IsFailure)
            {
                ShowStatus(desired.Error!.Message, error: true);
                return;
            }

            var current = await ResolveAsync(currentSource);
            if (current.IsFailure)
            {
                ShowStatus(current.Error!.Message, error: true);
                return;
            }

            var keep = KeepExtraTables;
            var result = await useCases.RunAsync<ICompareSchemaUseCase, Result<SchemaPlan>>(
                uc => Task.FromResult(uc.Execute(desired.Value, current.Value, keep)));
            if (result.IsFailure)
            {
                ShowStatus(result.Error!.Message, error: true);
                return;
            }

            _lastDesired = desired.Value;
            _comparedSource = Desired;
            Show(result.Value);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<Result<SchemaSnapshot>> ResolveAsync(CompareSource source) =>
        source.Snapshot is { } snapshot
            ? snapshot
            : await useCases.RunAsync<IReadSchemaUseCase, Result<SchemaSnapshot>>(
                uc => uc.ExecuteAsync(source.Workspace!.Session.SessionId.Value, null, CancellationToken.None));

    private void Show(SchemaPlan plan)
    {
        Groups.Clear();
        AddGroup(plan, SchemaDifferenceClass.Difference, Strings.CompareDifferences);
        AddGroup(plan, SchemaDifferenceClass.Incompatibility, Strings.CompareIncompatibilities);
        AddGroup(plan, SchemaDifferenceClass.NotVerifiable, Strings.CompareNotVerifiable);
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(CanExport));
        Summary.Clear();
        OnPropertyChanged(nameof(HasSummary));

        ScriptText = string.Join("\n\n", plan.Script.Statements.Select(s => (s.Destructive ? "-- " + Strings.CompareDestructive + "\n" : string.Empty) + s.Text + ";"));
        ScriptNotes.Clear();
        foreach (var note in plan.Script.Notes)
        {
            ScriptNotes.Add($"{(note.Blocking ? Strings.ModelScriptIncompatible : Strings.ModelScriptWarning)}: {note.Target}: {note.Message}");
        }

        OnPropertyChanged(nameof(HasScriptNotes));
        OnPropertyChanged(nameof(CanExport));
        _lastBlocking = plan.Script.HasBlockingNotes;
        Pending = null;
        ApplyCommand.NotifyCanExecuteChanged();
        var destructive = plan.Differences.Count(d => d.Destructive);
        ShowStatus(
            plan.HasNoChanges
                ? Strings.CompareNoChanges + (ShowReplaceOption ? " " + Strings.CompareCopyHint : string.Empty)
                : Strings.Format(Strings.CompareDone, plan.Script.Statements.Count, destructive),
            error: plan.Script.HasBlockingNotes);
    }

    private void AddGroup(SchemaPlan plan, SchemaDifferenceClass kind, string title)
    {
        var items = plan.Differences.Where(d => d.Class == kind).ToList();
        if (items.Count == 0)
        {
            return;
        }

        Groups.Add(new CompareGroupViewModel(
            $"{title} ({items.Count})",
            items.Select(d => new CompareLineViewModel(
                (d.Destructive ? "⚠ " + Strings.CompareDestructive + " · " : string.Empty) + $"{d.Target}: {d.Description}",
                kind == SchemaDifferenceClass.Incompatibility ? CompareSeverity.Severe
                : kind == SchemaDifferenceClass.NotVerifiable || d.Destructive ? CompareSeverity.Medium
                : CompareSeverity.Notice))));
    }

    /// <summary>Whether there is a comparison to export.</summary>
    public bool CanExport => HasGroups || HasScript;

    /// <summary>Export button.</summary>
    public string ExportText => Strings.CompareExport;

    /// <summary>Saves the result of the comparison as <c>txt</c>, <c>md</c> or <c>docx</c>.</summary>
    [RelayCommand]
    private async Task ExportAsync(string format)
    {
        if (!CanExport)
        {
            return;
        }

        var path = await files.PickDiagramSavePathAsync(Strings.CompareExportFileName + "." + format, format, CancellationToken.None);
        if (path is null)
        {
            return;
        }

        var title = Strings.CompareExportTitle;
        string[] header =
        [
            DateTime.Now.ToString("g", CultureInfo.CurrentCulture),
            $"{DesiredLabel}: {_comparedSource?.Label}",
            $"{CurrentLabel}: {Current?.Label}",
        ];
        var sections = Groups
            .Select(g => new ReportSection(g.Title, [.. g.Lines.Select(l => ((string?)l.SeverityText, (CompareSeverity?)l.Severity, l.Text))]))
            .ToList();
        if (ScriptNotes.Count > 0)
        {
            sections.Add(new ReportSection(ScriptNotesText, [.. ScriptNotes.Select(n => ((string?)null, (CompareSeverity?)null, n))]));
        }

        var written = format == "docx"
            ? await files.WriteBytesAsync(path, CompareReport.ToWord(title, header, sections, ScriptTitle, ScriptText), CancellationToken.None)
            : await files.WriteAsync(
                path,
                format == "md"
                    ? CompareReport.ToMarkdown(title, header, sections, ScriptTitle, ScriptText)
                    : CompareReport.ToText(title, header, sections, ScriptTitle, ScriptText),
                CancellationToken.None);
        ShowStatus(written.IsSuccess ? Strings.Format(Strings.CompareExported, path) : written.Error.Message, written.IsFailure);
        if (written.IsSuccess)
        {
            UserNotices.Post(false, Status);
        }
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
