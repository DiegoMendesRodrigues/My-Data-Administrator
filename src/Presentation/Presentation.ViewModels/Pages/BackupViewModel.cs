using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Backup;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Files;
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
/// The Backup page (RF-MDA-054, ADR-MDA-046 and 059): shows the commands, asks for confirmation (stronger for a restore) and runs a
/// backup or restore with the server's own commands or the vendor's program, then lists the history.
/// </summary>
public sealed partial class BackupViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces, IPathPickerService picker) : PageViewModel
{
    private BackupRequest? _pending;
    private int _historyLoad;
    private int _supportLoad;
    private CancellationTokenSource? _download;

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
    [NotifyCanExecuteChangedFor(nameof(BackupCommand), nameof(RestoreCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The file or folder, as typed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCommand), nameof(RestoreCommand))]
    private string _path = string.Empty;

    /// <summary>Whether a run is going.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCommand), nameof(RestoreCommand))]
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

    /// <summary>What the connection can do; <c>null</c> while unknown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCommand), nameof(RestoreCommand))]
    [NotifyPropertyChangedFor(
        nameof(IsSupported), nameof(CanRestore), nameof(ShowsRestore), nameof(Unavailable), nameof(IsUnavailable), nameof(UsesProgram), nameof(ProgramText),
        nameof(ProgramMissing), nameof(TypesPath), nameof(DatabaseType), nameof(CanDownload), nameof(DownloadQuestion), nameof(ManualInstall))]
    private BackupSupportDto? _support;

    /// <summary>Whether the connection has a backup.</summary>
    public bool IsSupported => Support?.Supported == true;

    /// <summary>Whether a restore is offered.</summary>
    public bool CanRestore => Support is { Supported: true, CanRestore: true };

    /// <summary>Whether the restore button is shown; it is hidden only when the connection is known to have no restore.</summary>
    public bool ShowsRestore => Support is not { Supported: true, CanRestore: false };

    /// <summary>Why there is no backup, or <c>null</c>.</summary>
    public string? Unavailable => Support is { Supported: false } support ? WhyNot(support) : null;

    /// <summary>Whether the connection has no backup.</summary>
    public bool IsUnavailable => Unavailable is not null;

    /// <summary>Whether the backup is made by a program of the vendor.</summary>
    public bool UsesProgram => Support is { Tools.Count: > 0 };

    /// <summary>Whether that program was not found.</summary>
    public bool ProgramMissing => Support is { Tools.Count: > 0, ToolPath: null };

    /// <summary>The program in use, or what to do to have it.</summary>
    public string? ProgramText => Support is not { Tools.Count: > 0 } support
        ? null
        : support.ToolPath is { } path
            ? Strings.Format(Strings.BackupProgramFound, path)
            : Strings.Format(Strings.BackupProgramMissing, support.Tools[0]);

    /// <summary>Text of the button that points to the programs.</summary>
    public string PickProgramsText => Strings.BackupPickPrograms;

    /// <summary>Whether the question about downloading the programs is open.</summary>
    [ObservableProperty]
    private bool _isAskingDownload;

    /// <summary>Whether the programs are being downloaded.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupCommand), nameof(RestoreCommand))]
    private bool _isDownloading;

    /// <summary>Downloaded part, from 0 to 100.</summary>
    [ObservableProperty]
    private double _downloadPercent;

    /// <summary>Whether the missing program can be downloaded.</summary>
    public bool CanDownload => ProgramMissing && Support?.Download is not null;

    /// <summary>Whether the program is missing and has to be installed by the user.</summary>
    public bool ManualInstall => ProgramMissing && Support?.Download is null;

    /// <summary>What would be downloaded, from where, how big and under which license.</summary>
    public string? DownloadQuestion => Support?.Download is { } package
        ? Strings.Format(Strings.BackupDownloadQuestion, package.Product, package.Version, package.Source, Math.Ceiling(package.Bytes / 1_000_000d), package.License)
        : null;

    /// <summary>Whether a confirmation waits.</summary>
    public bool HasConfirmation => ConfirmationText.Length > 0;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.BackupIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Whether the path has to be typed: it is on the machine of the server.</summary>
    public bool TypesPath => Support is { Supported: true, PathIsOnServer: true };

    /// <summary>The kind of database of the connection.</summary>
    public string? DatabaseType => Support is null ? null : Strings.Format(Strings.BackupDatabaseType, Support.ConnectorName, Connection?.Profile.Endpoint);

    /// <summary>Title of the details of the confirmation.</summary>
    public string DetailsText => Strings.BackupShowCommands;

    /// <summary>Label of the path box.</summary>
    public string PathLabel => Strings.BackupPath;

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
        if (Connection is null)
        {
            Connection = Connections.FirstOrDefault();
        }
        else
        {
            await LoadSupportAsync();
        }

        await LoadHistoryAsync();
    }

    /// <summary>Looks at <paramref name="workspace"/>, unless a run is going.</summary>
    public void Follow(SessionWorkspaceViewModel workspace)
    {
        if (!IsBusy)
        {
            Connection = workspace;
        }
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
        IsAskingDownload = false;
        CancelConfirmation();
        Steps.Clear();
        Status = null;
        PathNote = null;
        _ = LoadSupportAsync();
        _ = LoadHistoryAsync();
    }

    private bool CanRun() => Connection is not null && IsSupported && !ProgramMissing && !IsBusy && !IsDownloading && (!TypesPath || !string.IsNullOrWhiteSpace(Path));

    private bool CanRunRestore() => CanRun() && CanRestore;

    private async Task LoadSupportAsync()
    {
        var load = ++_supportLoad;
        Support = null;
        if (Connection is not { } connection)
        {
            return;
        }

        var session = connection.Session.SessionId.Value;
        var support = await useCases.RunAsync<IBackupUseCases, Result<BackupSupportDto>>(uc => uc.DescribeAsync(session, CancellationToken.None));
        if (load != _supportLoad)
        {
            return;
        }

        if (support.IsFailure)
        {
            Status = Messages.Translate(support.Error!.Message);
            return;
        }

        Support = support.Value;
        Path = string.Empty;
        PathNote = support.Value.PathIsOnServer ? Strings.BackupPathOnServer : null;
    }

    [RelayCommand]
    private void AskDownload() => IsAskingDownload = true;

    [RelayCommand]
    private void CancelDownload()
    {
        IsAskingDownload = false;
        _download?.Cancel();
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (Connection is not { } connection || Support?.Download is not { } package || IsDownloading)
        {
            return;
        }

        IsAskingDownload = false;
        IsDownloading = true;
        DownloadPercent = 0;
        Status = Strings.BackupDownloading;
        using var cancel = _download = new CancellationTokenSource();
        try
        {
            var session = connection.Session.SessionId.Value;
            var progress = new Progress<long>(received => DownloadPercent = 100d * received / package.Bytes);
            var token = cancel.Token;
            var done = await useCases.RunAsync<IBackupUseCases, Result<Unit>>(uc => uc.DownloadToolsAsync(session, progress, token));
            Status = done.IsCancelled ? null : done.IsFailure ? Localize(done.Error!.Code, done.Error.Message) : Strings.BackupDownloaded;
            if (!done.IsCancelled)
            {
                UserNotices.Post(done.IsFailure, Status);
            }
        }
        finally
        {
            _download = null;
            IsDownloading = false;
        }

        if (Connection == connection)
        {
            var message = Status;
            await LoadSupportAsync();
            Status = message;
        }
    }

    [RelayCommand]
    private async Task PickProgramsAsync()
    {
        if (Connection is not { } connection || await picker.PickFolderAsync(CancellationToken.None) is not { } folder)
        {
            return;
        }

        var session = connection.Session.SessionId.Value;
        var saved = await useCases.RunAsync<IBackupUseCases, Result<Unit>>(uc => uc.SetToolFolderAsync(session, folder, CancellationToken.None));
        if (saved.IsFailure)
        {
            Status = Localize(saved.Error!.Code, saved.Error.Message);
            UserNotices.Post(true, Status);
            return;
        }

        await LoadSupportAsync();
    }

    private static string SuggestedName(SessionWorkspaceViewModel connection, BackupSupportDto support)
    {
        var name = string.Concat(connection.Title.Split(System.IO.Path.GetInvalidFileNameChars())).Replace(' ', '-');
        var extension = support.ConnectorId switch
        {
            "sqlite" => ".db",
            "mysql" or "aurora-mysql" or "cloudsql-mysql" or "mariadb" => ".sql",
            "postgresql" or "alloydb" or "cloudsql-postgresql" or "aurora-postgresql" => ".dump",
            "firebird" => ".fbk",
            "mongodb" => ".archive",
            "redis" or "valkey" => ".rdb",
            _ => ".bak",
        };
        return (name.Length == 0 ? "backup" : name) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + extension;
    }

    private static string WhyNot(BackupSupportDto support) => Strings.Format(
        support.ConnectorId switch
        {
            "oracle" => Strings.BackupNoOracle,
            "db2" => Strings.BackupNoDb2,
            "cassandra" or "couchbase" or "couchdb" => Strings.BackupNoCluster,
            "dynamodb" or "cosmosdb" or "azure-sql" or "azure-sql-mi" or "cloudsql-sqlserver" or "aurora-dsql" => Strings.BackupNoManaged,
            _ => Strings.BackupNoOther,
        },
        support.ConnectorName);

    private static string Localize(string? code, string? message) => code switch
    {
        "backup.path_invalid" => Strings.BackupErrorPath,
        "backup.folder_missing" => Strings.BackupErrorFolder,
        "backup.file_missing" => Strings.BackupErrorFile,
        "backup.name_invalid" => Strings.BackupErrorName,
        "backup.database_required" => Strings.BackupErrorDatabase,
        "backup.auth_unsupported" => Strings.BackupErrorAuthentication,
        "backup.tls_unsupported" => Strings.BackupErrorTls,
        "tools.integrity_failed" => Strings.BackupDownloadIntegrity,
        "tools.download_failed" => Strings.BackupDownloadFailed,
        "tools.unpack_failed" => Strings.BackupDownloadUnpack,
        "backup.tool_missing" => Strings.Format(Strings.BackupProgramMissing, message?[(message.LastIndexOf(':') + 1)..].Trim() ?? string.Empty),
        "backup.tool_failed" => Strings.Format(Strings.BackupErrorProgram, message ?? string.Empty),
        "backup.tool_failed_to_start" => Strings.BackupErrorStart,
        "backup.tool_io_failed" => Strings.BackupErrorIo,
        "backup.verify_failed" => Strings.BackupErrorVerify,
        "backup.unsafe_file" => Strings.BackupErrorUnsafeFile,
        "query.read_only" or "query.read_only_violation" => Strings.BackupErrorReadOnly,
        _ => message is null ? code ?? string.Empty : ErrorTexts.Describe(code, message),
    };

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task BackupAsync() => ChooseAndAskAsync(BackupKinds.Backup);

    [RelayCommand(CanExecute = nameof(CanRunRestore))]
    private Task RestoreAsync() => ChooseAndAskAsync(BackupKinds.Restore);

    // The file is chosen in a dialog; only a path on a server machine has to be typed.
    private async Task ChooseAndAskAsync(string kind)
    {
        if (Connection is not { } connection || Support is not { Supported: true } support)
        {
            return;
        }

        CancelConfirmation();
        Status = null;
        if (!support.PathIsOnServer)
        {
            var name = SuggestedName(connection, support);
            var picked = support.PathIsFolder ? await picker.PickFolderAsync(CancellationToken.None)
                : kind == BackupKinds.Backup ? await picker.PickSaveAsync(name, CancellationToken.None)
                : await picker.PickOpenAsync(CancellationToken.None);
            if (picked is null)
            {
                return;
            }

            // DuckDB exports into a folder of its own, inside the chosen one.
            Path = support.PathIsFolder && kind == BackupKinds.Backup
                ? System.IO.Path.Combine(picked, System.IO.Path.GetFileNameWithoutExtension(name))
                : picked;
        }

        await AskAsync(kind);
    }

    // What will run, shown under the confirmation for whoever wants to see it.
    private async Task LoadStepsAsync(Guid sessionId, string kind, string path)
    {
        var request = new BackupPreviewRequest(sessionId, kind, path);
        var preview = await useCases.RunAsync<IBackupUseCases, Result<BackupPreviewDto>>(uc => uc.PreviewAsync(request, CancellationToken.None));
        Steps.Clear();
        if (preview.IsSuccess)
        {
            foreach (var step in preview.Value.Steps)
            {
                Steps.Add(step);
            }
        }
    }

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
                Status = Localize(asked.Error!.Code, asked.Error.Message);
                UserNotices.Post(true, Status);
                return;
            }

            if (asked.Value.Confirmation is { } prompt)
            {
                _pending = request with { ConfirmationToken = prompt.Token };
                ConfirmationText = Strings.Format(kind == BackupKinds.Restore ? Strings.BackupConfirmRestore : Strings.BackupConfirmBackup, request.Path)
                    + (prompt.Production ? Strings.BackupProduction : string.Empty);
                Status = null;
                await LoadStepsAsync(request.SessionId, kind, request.Path);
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
            Status = done.IsFailure ? Localize(done.Error!.Code, done.Error.Message) : Describe(done.Value);
            if (done.IsSuccess && done.Value.Done && request.Kind == BackupKinds.Backup)
            {
                Status = Strings.Format(Strings.BackupSavedIn, request.Path);
            }

            UserNotices.Post(done.IsFailure || !done.Value.Done, Status);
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
        Steps.Clear();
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
        result.Done ? (result.Verified == true ? Strings.BackupDoneVerified : Strings.BackupDone) : Strings.Format(Strings.BackupFailed, Localize(result.ErrorCode, Messages.Translate(result.Message)));
}
