using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schema;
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

/// <summary>One group of results: its title and the lines under it.</summary>
public sealed class CompareGroupViewModel(string title, IEnumerable<string> lines) : ViewModelBase
{
    /// <summary>Title with the count.</summary>
    public string Title { get; } = title;

    /// <summary>The lines.</summary>
    public ObservableCollection<string> Lines { get; } = [.. lines];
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
            Pending.Plan.Script.Statements.Count, Pending.Plan.Script.Statements.Count(s => s.Destructive), Current?.Label ?? string.Empty);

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
            var request = new SyncRequest(workspace.Session.SessionId.Value, desired);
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
            var request = new SyncRequest(workspace.Session.SessionId.Value, desired, confirmation.Token);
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
                    UserNotices.Post(false, Status);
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

            var result = await useCases.RunAsync<ICompareSchemaUseCase, Result<SchemaPlan>>(
                uc => Task.FromResult(uc.Execute(desired.Value, current.Value)));
            if (result.IsFailure)
            {
                ShowStatus(result.Error!.Message, error: true);
                return;
            }

            _lastDesired = desired.Value;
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

        ScriptText = string.Join("\n\n", plan.Script.Statements.Select(s => (s.Destructive ? "-- " + Strings.CompareDestructive + "\n" : string.Empty) + s.Text + ";"));
        ScriptNotes.Clear();
        foreach (var note in plan.Script.Notes)
        {
            ScriptNotes.Add($"{(note.Blocking ? Strings.ModelScriptIncompatible : Strings.ModelScriptWarning)}: {note.Target}: {note.Message}");
        }

        OnPropertyChanged(nameof(HasScriptNotes));
        _lastBlocking = plan.Script.HasBlockingNotes;
        Pending = null;
        ApplyCommand.NotifyCanExecuteChanged();
        var destructive = plan.Differences.Count(d => d.Destructive);
        ShowStatus(
            plan.HasNoChanges
                ? Strings.CompareNoChanges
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
            items.Select(d => (d.Destructive ? "⚠ " + Strings.CompareDestructive + " · " : string.Empty) + $"{d.Target}: {d.Description}")));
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
