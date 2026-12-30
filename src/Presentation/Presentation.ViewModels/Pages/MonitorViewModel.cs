using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>
/// The Sessions page (RF-MDA-050, ADR-MDA-042): the server's sessions and lock waits of an open connection, with where the
/// numbers come from and when they were read. Ending a session asks first (the confirmation comes from the use case) and
/// never offers to end the session the application itself uses.
/// </summary>
public sealed partial class MonitorViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private KillSessionRequest? _pendingRequest;

    /// <inheritdoc />
    public override string Title => Strings.NavMonitor;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The sessions of the server.</summary>
    public ObservableCollection<SessionInfoDto> Sessions { get; } = [];

    /// <summary>The lock waits of the server.</summary>
    public ObservableCollection<LockInfoDto> Locks { get; } = [];

    /// <summary>Who blocks whom, from the same waits.</summary>
    public ObservableCollection<LockNodeViewModel> LockRoots { get; } = [];

    /// <summary>The session picked in the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedNodeQuery))]
    [NotifyCanExecuteChangedFor(nameof(EndCommand))]
    private LockNodeViewModel? _selectedNode;

    /// <summary>Whether the waits show as a flat list instead of the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTree), nameof(ShowList))]
    private bool _asList;

    /// <summary>Whether the page reads again every few seconds.</summary>
    [ObservableProperty]
    private bool _autoRefresh;

    /// <summary>Whether the tree shows.</summary>
    public bool ShowTree => !AsList && Locks.Count > 0;

    /// <summary>Whether the flat list shows.</summary>
    public bool ShowList => AsList && Locks.Count > 0;

    /// <summary>Label of the list option.</summary>
    public string AsListText => Strings.MonitorLockAsList;

    /// <summary>Label of the automatic reading.</summary>
    public string AutoRefreshText => Strings.MonitorAutoRefresh;

    /// <summary>The statement of the picked node, when the server gave one.</summary>
    public string? SelectedNodeQuery => SelectedNode?.Query;

    partial void OnSelectedNodeChanged(LockNodeViewModel? value)
    {
        if (value is not null)
        {
            SelectedSession = null;
        }
    }

    partial void OnSelectedSessionChanged(SessionInfoDto? value)
    {
        if (value is not null)
        {
            SelectedNode = null;
        }
    }

    /// <summary>One tick of the automatic reading; does nothing while a read or a confirmation is pending.</summary>
    public async Task AutoRefreshTickAsync()
    {
        if (AutoRefresh && CanRefresh() && !HasPendingEnd)
        {
            await RefreshAsync();
        }
    }

    private void ShowLocks(IReadOnlyList<LockInfoDto> locks)
    {
        var picked = SelectedNode?.Id;
        Replace(Locks, locks);
        Replace(LockRoots, LockTree.Build(locks));
        SelectedNode = picked is null ? null : Find(LockRoots, picked);
        OnPropertyChanged(nameof(ShowTree));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(NoLocks));

        static LockNodeViewModel? Find(IEnumerable<LockNodeViewModel> nodes, string id) =>
            nodes.Select(n => n.Id == id ? n : Find(n.Children, id)).FirstOrDefault(n => n is not null);
    }

    private static string? NoticeText(string notice) => notice switch
    {
        "permission" => Strings.MonitorLocksDenied,
        "performance_schema" => Strings.MonitorLocksNoMetadata,
        "extra_failed" => Strings.MonitorLocksExtraFailed,
        "truncated" => Strings.MonitorLocksTruncated,
        _ => null,
    };

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(EndCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The session picked in the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EndCommand))]
    private SessionInfoDto? _selectedSession;

    /// <summary>Whether a read or an end is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(EndCommand))]
    private bool _isBusy;

    /// <summary>The message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Where the numbers come from and when they were read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoLocks))]
    private string? _sourceText;

    /// <summary>What the user has to confirm, when an end is waiting.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingEnd))]
    private string? _pendingEndText;

    /// <summary>Why the lock waits could not be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLocksNote), nameof(NoLocks))]
    private string? _locksNote;

    /// <summary>Whether there is a note about the locks.</summary>
    public bool HasLocksNote => LocksNote is not null;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether an end waits for the answer.</summary>
    public bool HasPendingEnd => PendingEndText is not null;

    /// <summary>Whether there are no lock waits to show.</summary>
    public bool NoLocks => Locks.Count == 0 && SourceText is not null && LocksNote is null;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.MonitorIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Heading of the sessions list.</summary>
    public string SessionsTitle => Strings.MonitorSessionsTitle;

    /// <summary>Heading of the lock list.</summary>
    public string LocksTitle => Strings.MonitorLocksTitle;

    /// <summary>Refresh button.</summary>
    public string RefreshText => Strings.MonitorRefresh;

    /// <summary>End-session button.</summary>
    public string EndText => Strings.MonitorEnd;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.MonitorConfirmEnd;

    /// <summary>Keep button.</summary>
    public string KeepText => Strings.MonitorKeep;

    /// <summary>Text shown when nobody waits.</summary>
    public string NoLocksText => Strings.MonitorNoLocks;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        Connection ??= Connections.FirstOrDefault();
        if (Connection is null)
        {
            Sessions.Clear();
            ShowLocks([]);
            LocksNote = null;
            SourceText = null;
            ShowStatus(Strings.MonitorNeedConnection, error: false);
            return;
        }

        await RefreshAsync();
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
        PendingEndText = null;
        _pendingRequest = null;

        // The rows are of the previous server: ending one of them would hit another session here.
        Sessions.Clear();
        ShowLocks([]);
        LocksNote = null;
        SourceText = null;
        if (value is not null)
        {
            _ = RefreshAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var id = connection.Session.SessionId.Value;
            var sessions = await useCases.RunAsync<IMonitoringUseCases, Result<SessionsSnapshotDto>>(uc => uc.ListSessionsAsync(id, CancellationToken.None));
            if (connection != Connection)
            {
                return; // Another connection was picked meanwhile: this answer is not about it.
            }

            if (sessions.IsFailure)
            {
                Sessions.Clear();
                ShowLocks([]);
                SourceText = null;
                ShowStatus(sessions.Error!.Code == "monitor.unsupported" ? Strings.MonitorUnsupported : Messages.Translate(sessions.Error.Message), error: true);
                return;
            }

            var locks = await useCases.RunAsync<IMonitoringUseCases, Result<LocksSnapshotDto>>(uc => uc.ListLocksAsync(id, CancellationToken.None));
            if (connection != Connection)
            {
                return;
            }

            // The session of the application is listed, marked: without it a user who only sees their own would get an empty list.
            Replace(Sessions, sessions.Value.Sessions.Select(s => s.IsCurrent ? s with { State = Strings.Format(Strings.MonitorOwnSession, s.State) } : s));
            ShowLocks(locks.IsSuccess ? locks.Value.Locks : []);
            SourceText = Strings.Format(
                Strings.MonitorSource,
                sessions.Value.Origin,
                sessions.Value.Granularity == MonitorGranularity.Instantaneous ? Strings.MonitorGranularityInstantaneous : sessions.Value.Granularity,
                sessions.Value.CollectedAtUtc.ToLocalTime().ToString("T", System.Globalization.CultureInfo.CurrentCulture));
            var notices = locks.IsSuccess ? string.Join(" ", locks.Value.Notices.Select(NoticeText).OfType<string>()) : string.Empty;
            LocksNote = locks.IsSuccess ? (notices.Length == 0 ? null : notices)
                : locks.Error!.Category == ErrorCategory.Authorization ? Strings.MonitorLocksDenied
                : Strings.Format(Strings.MonitorLocksFailed, Messages.Translate(locks.Error.Message));
            OnPropertyChanged(nameof(NoLocks));
            if (StatusIsError || Status == Strings.MonitorNeedConnection)
            {
                Status = null;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRefresh() => Connection is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanEnd))]
    private async Task EndAsync()
    {
        if (Connection is null || (SelectedNode?.Id ?? SelectedSession?.Id) is not { } target)
        {
            return;
        }

        await SendEndAsync(new KillSessionRequest(Connection.Session.SessionId.Value, target, null));
    }

    private bool CanEnd() => Connection is not null && !IsBusy
        && (SelectedNode is { CanEnd: true } || SelectedSession is { IsCurrent: false });

    /// <summary>Confirms the end the use case asked about.</summary>
    [RelayCommand]
    private async Task ConfirmEndAsync()
    {
        if (_pendingRequest is { } request)
        {
            PendingEndText = null;
            await SendEndAsync(request);
        }
    }

    /// <summary>Drops the end that waits for the answer.</summary>
    [RelayCommand]
    private void KeepSession()
    {
        PendingEndText = null;
        _pendingRequest = null;
    }

    private async Task SendEndAsync(KillSessionRequest request)
    {
        IsBusy = true;
        try
        {
            var result = await useCases.RunAsync<IMonitoringUseCases, Result<KillSessionResultDto>>(uc => uc.KillSessionAsync(request, CancellationToken.None));
            if (result.IsFailure)
            {
                ShowStatus(Messages.Translate(result.Error!.Message), error: true);
                return;
            }

            var answer = result.Value;
            if (answer.Confirmation is { } prompt)
            {
                _pendingRequest = request with { ConfirmationToken = prompt.Token };
                PendingEndText = Strings.Format(prompt.Production ? Strings.MonitorEndPromptProduction : Strings.MonitorEndPrompt, request.TargetSessionId);
                return;
            }

            if (!answer.Done)
            {
                ShowStatus(Messages.Translate(answer.Message) ?? answer.ErrorCode ?? string.Empty, error: true);
                return;
            }

            ShowStatus(Strings.Format(Strings.MonitorEnded, request.TargetSessionId), error: false);
            UserNotices.Post(false, Status);
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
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
