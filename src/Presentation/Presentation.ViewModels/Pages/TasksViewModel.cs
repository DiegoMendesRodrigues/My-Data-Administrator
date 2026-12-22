using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Schedule;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One task in the list.</summary>
/// <param name="Id">Task id.</param>
/// <param name="Text">What the task is and when it runs next.</param>
/// <param name="Enabled">Whether it runs.</param>
public sealed record TaskRow(Guid Id, string Text, bool Enabled)
{
    /// <summary>Label of the on/off button.</summary>
    public string ToggleText => Enabled ? Strings.TasksDisable : Strings.TasksEnable;
}

/// <summary>One run in the history.</summary>
/// <param name="Text">What happened.</param>
public sealed record TaskRunRow(string Text);

/// <summary>The Tasks page (RF-MDA-055, ADR-MDA-047): local schedule of read-only queries and backups, with its history.</summary>
public sealed partial class TasksViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private CreateScheduledTaskRequest? _pending;
    private int _refresh;

    /// <inheritdoc />
    public override string Title => Strings.NavTasks;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The kinds of task.</summary>
    public IReadOnlyList<ChoiceItem> Kinds { get; } = [new(TaskKinds.Query, Strings.TasksKindQuery), new(TaskKinds.Backup, Strings.TasksKindBackup)];

    /// <summary>The kinds of schedule.</summary>
    public IReadOnlyList<ChoiceItem> Schedules { get; } =
    [
        new(ScheduleKinds.Interval, Strings.TasksScheduleInterval),
        new(ScheduleKinds.Daily, Strings.TasksScheduleDaily),
        new(ScheduleKinds.Weekly, Strings.TasksScheduleWeekly),
    ];

    /// <summary>The days of the week, Sunday first.</summary>
    public IReadOnlyList<ChoiceItem> Days { get; } =
        [.. Enumerable.Range(0, 7).Select(d => new ChoiceItem(d.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)d)))];

    /// <summary>The tasks of the connection.</summary>
    public ObservableCollection<TaskRow> Tasks { get; } = [];

    /// <summary>The runs.</summary>
    public ObservableCollection<TaskRunRow> Runs { get; } = [];

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>Name of the new task.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Kind of the new task.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PayloadLabel), nameof(PayloadExample))]
    private ChoiceItem? _selectedKind;

    /// <summary>The statement or the backup path.</summary>
    [ObservableProperty]
    private string _payload = string.Empty;

    /// <summary>Kind of schedule.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInterval), nameof(ShowTime), nameof(ShowDay))]
    private ChoiceItem? _selectedSchedule;

    /// <summary>Minutes between runs, as typed.</summary>
    [ObservableProperty]
    private string _intervalMinutesText = "60";

    /// <summary>Time of day, as typed.</summary>
    [ObservableProperty]
    private string _timeText = "03:00";

    /// <summary>Day of the week.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedDay;

    /// <summary>Timeout of one attempt in seconds, as typed.</summary>
    [ObservableProperty]
    private string _timeoutText = "300";

    /// <summary>Attempts, as typed.</summary>
    [ObservableProperty]
    private string _attemptsText = "1";

    /// <summary>Wait between attempts in seconds, as typed.</summary>
    [ObservableProperty]
    private string _retryWaitText = "30";

    /// <summary>Whether a backup task may run on a production connection.</summary>
    [ObservableProperty]
    private bool _allowProduction;

    /// <summary>The text the user must confirm; empty when nothing waits.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConfirmation))]
    private string _confirmationText = string.Empty;

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether a confirmation waits.</summary>
    public bool HasConfirmation => ConfirmationText.Length > 0;

    /// <summary>Label of the payload box, by kind.</summary>
    public string PayloadLabel => SelectedKind?.Value == TaskKinds.Backup ? Strings.TasksPayloadBackup : Strings.TasksPayloadQuery;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.TasksIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Whether the schedule asks for minutes between runs.</summary>
    public bool ShowInterval => SelectedSchedule is null or { Value: ScheduleKinds.Interval };

    /// <summary>Whether the schedule asks for a time of day.</summary>
    public bool ShowTime => !ShowInterval;

    /// <summary>Whether the schedule asks for a day of the week.</summary>
    public bool ShowDay => SelectedSchedule is { Value: ScheduleKinds.Weekly };

    /// <summary>Example of what to type.</summary>
    public string PayloadExample => SelectedKind?.Value == TaskKinds.Backup ? string.Empty : "SELECT * FROM invites WHERE used_at IS NULL";

    /// <summary>Name label.</summary>
    public string NameLabel => Strings.TasksName;

    /// <summary>Kind label.</summary>
    public string KindLabel => Strings.TasksKind;

    /// <summary>Schedule label.</summary>
    public string ScheduleLabel => Strings.TasksSchedule;

    /// <summary>Minutes label.</summary>
    public string EveryLabel => Strings.TasksEvery;

    /// <summary>Time label.</summary>
    public string TimeLabel => Strings.TasksTimeOfDay;

    /// <summary>Day label.</summary>
    public string DayLabel => Strings.TasksDay;

    /// <summary>Timeout label.</summary>
    public string TimeoutLabel => Strings.TasksTimeout;

    /// <summary>Attempts label.</summary>
    public string AttemptsLabel => Strings.TasksAttempts;

    /// <summary>Wait label.</summary>
    public string RetryWaitLabel => Strings.TasksRetryWait;

    /// <summary>Production label.</summary>
    public string AllowProductionLabel => Strings.TasksAllowProduction;

    /// <summary>Create button.</summary>
    public string CreateText => Strings.TasksCreate;

    /// <summary>Confirm button.</summary>
    public string ConfirmText => Strings.TasksConfirm;

    /// <summary>Cancel button.</summary>
    public string CancelText => Strings.TasksCancel;

    /// <summary>Run-now button.</summary>
    public string RunNowText => Strings.TasksRunNow;

    /// <summary>Delete button.</summary>
    public string DeleteText => Strings.TasksDelete;

    /// <summary>Tasks heading.</summary>
    public string ListText => Strings.TasksList;

    /// <summary>History heading.</summary>
    public string HistoryText => Strings.TasksHistory;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        SelectedKind ??= Kinds[0];
        SelectedSchedule ??= Schedules[0];
        SelectedDay ??= Days[1];
        Connection ??= Connections.FirstOrDefault();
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
        CancelConfirmation();
        _ = RefreshAsync();
    }

    /// <summary>Reloads the tasks and the history.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        var refresh = ++_refresh;
        if (Connection is not { } connection)
        {
            Tasks.Clear();
            Runs.Clear();
            Status = Strings.TasksNeedConnection;
            return;
        }

        var id = connection.Session.ConnectionId.Value;
        var tasks = await useCases.RunAsync<IScheduleUseCases, Result<IReadOnlyList<ScheduledTaskDto>>>(uc => uc.ListTasksAsync(id, CancellationToken.None));
        var runs = await useCases.RunAsync<IScheduleUseCases, Result<IReadOnlyList<ScheduledRunDto>>>(uc => uc.ListRunsAsync(null, CancellationToken.None));
        if (refresh != _refresh)
        {
            return; // A newer refresh answers: two of them must not fill the lists twice.
        }

        Tasks.Clear();
        Runs.Clear();
        if (tasks.IsSuccess)
        {
            foreach (var task in tasks.Value)
            {
                Tasks.Add(new TaskRow(task.Id, Strings.Format(
                    Strings.TasksTaskText, task.Name,
                    task.Kind == TaskKinds.Backup ? Strings.TasksKindBackup : Strings.TasksKindQuery,
                    Schedules.FirstOrDefault(s => s.Value == task.ScheduleKind)?.Label ?? task.ScheduleKind,
                    task.NextRunUtc is { } next && task.Enabled ? next.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : Strings.TasksNextOff), task.Enabled));
            }
        }

        var known = tasks.IsSuccess ? tasks.Value.Select(t => t.Id).ToHashSet() : [];
        if (runs.IsSuccess)
        {
            foreach (var run in runs.Value.Where(r => known.Contains(r.TaskId)))
            {
                Runs.Add(new TaskRunRow(Strings.Format(
                    Strings.TasksRunText, run.StartedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), run.TaskName,
                    run.Outcome switch
                    {
                        "succeeded" => Strings.TasksOutcomeSucceeded,
                        "skipped" => Strings.TasksOutcomeSkipped,
                        "missed" => Strings.TasksOutcomeMissed,
                        _ => Strings.TasksOutcomeFailed,
                    },
                    TimeSpan.FromMilliseconds(run.DurationMilliseconds).ToString("g", CultureInfo.CurrentCulture), run.Attempts,
                    run.Rows is { } rows ? Strings.Format(Strings.TasksRowsText, rows) : (run.ErrorCode is null ? string.Empty : " " + run.ErrorCode))));
            }
        }

        Status = tasks.IsFailure ? tasks.Error!.Message : (Tasks.Count == 0 ? Strings.TasksNone : null);
    }

    private bool CanCreate() => Connection is not null;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        if (Connection is not { } connection || SelectedKind is null || SelectedSchedule is null)
        {
            return;
        }

        if (!TryInt(IntervalMinutesText, out var minutes) || !TryTime(TimeText, out var timeOfDay)
            || !TryInt(TimeoutText, out var timeout) || !TryInt(AttemptsText, out var attempts) || !TryInt(RetryWaitText, out var wait))
        {
            Status = Strings.TasksInvalidNumber;
            UserNotices.Post(true, Status);
            return;
        }

        var request = new CreateScheduledTaskRequest(
            connection.Session.SessionId.Value, Name, SelectedKind.Value, Payload, SelectedSchedule.Value, minutes * 60, timeOfDay,
            int.Parse(SelectedDay?.Value ?? "1", CultureInfo.InvariantCulture), timeout, attempts, wait, AllowProduction, null);
        await SendAsync(request);
    }

    /// <summary>Creates the task that was confirmed.</summary>
    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_pending is not { } request)
        {
            return;
        }

        _pending = null;
        ConfirmationText = string.Empty;
        await SendAsync(request);
    }

    /// <summary>Drops the confirmation without creating anything.</summary>
    [RelayCommand]
    private void CancelConfirmation()
    {
        _pending = null;
        ConfirmationText = string.Empty;
    }

    private async Task SendAsync(CreateScheduledTaskRequest request)
    {
        var result = await useCases.RunAsync<IScheduleUseCases, Result<CreateScheduledTaskResultDto>>(uc => uc.CreateAsync(request, CancellationToken.None));
        if (result.IsFailure)
        {
            Status = result.Error!.Message;
            UserNotices.Post(true, Status);
            return;
        }

        if (result.Value.Confirmation is { } prompt)
        {
            _pending = request with { ConfirmationToken = prompt.Token };
            ConfirmationText = Strings.Format(Strings.TasksConfirmBackup, request.Payload);
            Status = null;
            return;
        }

        Name = string.Empty;
        Payload = string.Empty;
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task ToggleAsync(TaskRow? row)
    {
        if (row is null)
        {
            return;
        }

        await useCases.RunAsync<IScheduleUseCases, Result<Unit>>(uc => uc.SetEnabledAsync(row.Id, !row.Enabled, CancellationToken.None));
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task RunNowAsync(TaskRow? row)
    {
        if (row is null)
        {
            return;
        }

        var run = await useCases.RunAsync<IScheduleUseCases, Result<ScheduledRunDto>>(uc => uc.RunNowAsync(row.Id, CancellationToken.None));
        await RefreshAsync();
        Status = run.IsFailure ? run.Error!.Message : Strings.Format(Strings.TasksRunDone, run.Value.Outcome);
        UserNotices.Post(run.IsFailure, Status);
    }

    [RelayCommand]
    private async Task DeleteAsync(TaskRow? row)
    {
        if (row is null)
        {
            return;
        }

        await useCases.RunAsync<IScheduleUseCases, Result<Unit>>(uc => uc.DeleteAsync(row.Id, CancellationToken.None));
        await RefreshAsync();
    }

    private static bool TryInt(string text, out int value) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0;

    private static bool TryTime(string text, out int minutes)
    {
        minutes = 0;
        var parts = text.Trim().Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hour) || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minute)
            || hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return false;
        }

        minutes = hour * 60 + minute;
        return true;
    }
}
