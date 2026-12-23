using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One line of the history.</summary>
/// <param name="When">Date and time.</param>
/// <param name="Operation">Backup or restore.</param>
/// <param name="Connection">The connection.</param>
/// <param name="Path">File or folder.</param>
/// <param name="Result">How it ended.</param>
/// <param name="Duration">How long it took.</param>
/// <param name="IsProblem">Whether it did not succeed.</param>
public sealed record BackupRunRow(string When, string Operation, string Connection, string Path, string Result, string Duration, bool IsProblem);

/// <summary>
/// The Backup page (RF-MDA-054, ADR-MDA-046): shows the commands, asks for confirmation (stronger for a restore) and runs a
/// backup or restore with the server's own commands, then lists the history.
/// </summary>
public sealed partial class BackupViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private BackupRequest? _pending;
    private int _historyLoad;

    /// <inheritdoc />
    public override string Title => Strings.NavBackup;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The commands that would be sent.</summary>
    public ObservableCollection<string> Steps { get; } = [];

    /// <summary>The history.</summary>
    public ObservableCollection<BackupRunRow> History { get; } = [];

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(BackupCommand), nameof(RestoreCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The file or folder, as typed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(BackupCommand), nameof(RestoreCommand))]
    private string _path = string.Empty;

    /// <summary>Whether a run is going.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(BackupCommand), nameof(RestoreCommand))]
    private bool _isBusy;

    /// <summary>The text the user must confirm; empty when nothing waits.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfirmation))]
    private string _confirmationText = string.Empty;

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>A note that the path is on the server, when it is.</summary>
    [ObservableProperty]
    private string? _pathNote;

    /// <summary>Whether a confirmation waits.</summary>
    public bool HasConfirmation => ConfirmationText.Length > 0;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.BackupIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Label of the path box.</summary>
    public string PathLabel => Strings.BackupPath;

    /// <summary>Preview button.</summary>
    public string PreviewText => Strings.BackupShowCommands;

    /// <summary>Backup button.</summary>
    public string BackupText => Strings.BackupDoBackup;

    /// <summary>Restore button.</summary>
    public string RestoreText => Strings.BackupDoRestore;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.BackupConfirm;

    /// <summary>Cancel button.</summary>
    public string CancelText => Strings.BackupCancel;

    /// <summary>Whether nothing was done yet.</summary>
    public bool HasNoHistory => History.Count == 0;

    /// <summary>Column header.</summary>
    public string WhenHeader => Strings.ColWhen;

    /// <summary>Column header.</summary>
    public string OperationHeader => Strings.ColOperation;

    /// <summary>Column header.</summary>
    public string ConnectionHeader => Strings.ColConnection;

    /// <summary>Column header.</summary>
    public string PathHeader => Strings.ColPath;

    /// <summary>Column header.</summary>
    public string ResultHeader => Strings.ColResult;

    /// <summary>Column header.</summary>
    public string DurationHeader => Strings.ColDuration;

    /// <summary>History heading.</summary>
    public string HistoryText => Strings.BackupHistory;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        Connection ??= Connections.FirstOrDefault();
        await LoadHistoryAsync();
    }

    /// <inheritdoc />
    public override void OnWorkspaceClosed(SessionWorkspaceViewModel workspace)
    {
        if (Connection == workspace)
        {
            Connection = null;
        }
    }

    partial void OnConnectionChanged(SessionWorkspaceViewModel? value)
    {
        CancelConfirmation();
        Steps.Clear();
        _ = LoadHistoryAsync();
    }

    private bool CanRun() => Connection is not null && !IsBusy && !string.IsNullOrWhiteSpace(Path);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task PreviewAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        var request = new BackupPreviewRequest(connection.Session.SessionId.Value, BackupKinds.Backup, Path.Trim());
        var preview = await useCases.RunAsync<IBackupUseCases, Result<BackupPreviewDto>>(uc => uc.PreviewAsync(request, CancellationToken.None));
        Steps.Clear();
        if (preview.IsFailure)
        {
            Status = preview.Error!.Message;
            UserNotices.Post(true, Status);
            return;
        }

        foreach (var step in preview.Value.Steps)
        {
            Steps.Add(step);
        }

        PathNote = preview.Value.PathIsOnServer ? Strings.BackupPathOnServer : null;
        Status = null;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task BackupAsync() => AskAsync(BackupKinds.Backup);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task RestoreAsync() => AskAsync(BackupKinds.Restore);

    private async Task AskAsync(string kind)
    {
        if (Connection is not { } connection)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var request = new BackupRequest(connection.Session.SessionId.Value, kind, Path.Trim(), null);
            var asked = await useCases.RunAsync<IBackupUseCases, Result<BackupResultDto>>(uc => uc.RunAsync(request, CancellationToken.None));
            if (asked.IsFailure)
            {
                Status = asked.Error!.Message;
                UserNotices.Post(true, Status);
                return;
            }

            if (asked.Value.Confirmation is { } prompt)
            {
                _pending = request with { ConfirmationToken = prompt.Token };
                ConfirmationText = Strings.Format(kind == BackupKinds.Restore ? Strings.BackupConfirmRestore : Strings.BackupConfirmBackup, request.Path)
                    + (prompt.Production ? Strings.BackupProduction : string.Empty);
                Status = null;
                return;
            }

            Status = Describe(asked.Value);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs what was confirmed.</summary>
    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_pending is not { } request)
        {
            return;
        }

        _pending = null;
        ConfirmationText = string.Empty;
        IsBusy = true;
        try
        {
            var done = await useCases.RunAsync<IBackupUseCases, Result<BackupResultDto>>(uc => uc.RunAsync(request, CancellationToken.None));
            Status = done.IsFailure ? done.Error!.Message : Describe(done.Value);
            UserNotices.Post(done.IsFailure, Status);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadHistoryAsync();
    }

    /// <summary>Drops the confirmation without running anything.</summary>
    [RelayCommand]
    private void CancelConfirmation()
    {
        _pending = null;
        ConfirmationText = string.Empty;
    }

    private async Task LoadHistoryAsync()
    {
        var load = ++_historyLoad;
        var id = Connection?.Session.ConnectionId.Value;
        var runs = await useCases.RunAsync<IBackupUseCases, Result<IReadOnlyList<BackupRunDto>>>(uc => uc.ListRunsAsync(id, CancellationToken.None));
        if (load != _historyLoad)
        {
            return; // A newer load answers: two of them must not fill the list twice.
        }

        History.Clear();
        OnPropertyChanged(nameof(HasNoHistory));
        if (runs.IsFailure)
        {
            return;
        }

        foreach (var run in runs.Value)
        {
            var connection = Connections.FirstOrDefault(c => c.Session.ConnectionId.Value == run.ConnectionId);
            History.Add(new BackupRunRow(
                run.StartedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                run.Kind == BackupKinds.Restore ? Strings.OpRestore : Strings.OpBackup,
                connection?.Title ?? string.Empty,
                run.Path,
                run.Outcome switch
                {
                    "succeeded" => run.Verified == true ? Strings.BackupOutcomeVerified : Strings.BackupOutcomeSucceeded,
                    "cancelled" => Strings.BackupOutcomeCancelled,
                    _ => run.ErrorCode is { Length: > 0 } code ? Strings.Format(Strings.BackupOutcomeFailedWith, code) : Strings.BackupOutcomeFailed,
                },
                DurationText.Of(run.DurationMilliseconds),
                run.Outcome != "succeeded"));
        }

        OnPropertyChanged(nameof(HasNoHistory));
    }

    private static string Describe(BackupResultDto result) =>
        result.Done ? (result.Verified == true ? Strings.BackupDoneVerified : Strings.BackupDone) : Strings.Format(Strings.BackupFailed, result.Message ?? result.ErrorCode ?? string.Empty);
}
