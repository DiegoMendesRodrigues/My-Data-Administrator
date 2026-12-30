using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.Monitoring;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Pages;

/// <summary>One rule in the list.</summary>
/// <param name="Id">Rule id.</param>
/// <param name="Text">What the rule says.</param>
/// <param name="StateText">Firing, normal, off, silenced.</param>
/// <param name="Enabled">Whether the rule is on.</param>
/// <param name="Silenced">Whether the rule is silenced now.</param>
public sealed record AlertRuleRow(Guid Id, string Text, string StateText, bool Enabled, bool Silenced)
{
    /// <summary>Label of the on/off button.</summary>
    public string ToggleText => Enabled ? Strings.AlertsDisable : Strings.AlertsEnable;

    /// <summary>Label of the silence button.</summary>
    public string SilenceText => Silenced ? Strings.AlertsUnsilence : Strings.AlertsSilence;
}

/// <summary>One line of the history.</summary>
/// <param name="When">Date and time.</param>
/// <param name="Metric">What was measured.</param>
/// <param name="State">What happened to the alert.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Fired">Whether the limit was passed (otherwise it went back to normal).</param>
/// <param name="RuleId">The rule that changed.</param>
/// <param name="CanDismiss">Whether this is the firing the status bar is showing for the rule.</param>
public sealed record AlertEventRow(string When, string Metric, string State, string Value, bool Fired, Guid RuleId, bool CanDismiss)
{
    /// <summary>Tooltip of the dismiss button.</summary>
    public string DismissText => Strings.AlertsDismiss;
}

/// <summary>A rule that is firing now, whatever its connection.</summary>
/// <param name="Text">Connection and what the rule says.</param>
/// <param name="Detail">Since when and with which value.</param>
/// <param name="RuleId">The rule.</param>
public sealed record FiringAlertRow(string Text, string Detail, Guid RuleId)
{
    /// <summary>Tooltip of the dismiss button.</summary>
    public string DismissText => Strings.AlertsDismiss;
}

/// <summary>The Alerts page (RF-MDA-053, ADR-MDA-045): local rules on the metric history, their state and history.</summary>
public sealed partial class AlertsViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private const int PageSize = 50;

    private int _refresh;
    private List<AlertEventRow> _history = [];

    /// <summary>Page of the history being shown, from 1.</summary>
    [ObservableProperty]
    private int _pageNumber = 1;

    /// <summary>How many pages the history has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaging))]
    private int _pageCount = 1;

    /// <summary>Whether the history has more than one page.</summary>
    public bool HasPaging => PageCount > 1;

    /// <inheritdoc />
    public override string Title => Strings.NavAlerts;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => workspaces.Workspaces;

    /// <summary>The metrics a rule can watch.</summary>
    public IReadOnlyList<ChoiceItem> Metrics { get; } =
    [
        new(MetricNames.Connections, Strings.MetricsConnections),
        new(MetricNames.ActiveSessions, Strings.MetricsActiveSessions),
        new(MetricNames.TransactionsPerSecond, Strings.MetricsTransactionsPerSecond),
        new(MetricNames.CacheHitRatio, Strings.MetricsCacheHitRatio),
        new(MetricNames.DatabaseSizeBytes, Strings.MetricsDatabaseSize),
    ];

    /// <summary>The comparators.</summary>
    public IReadOnlyList<ChoiceItem> Comparators { get; } = [new("gt", Strings.AlertsGreater), new("lt", Strings.AlertsLess)];

    /// <summary>The rules of the connection.</summary>
    public ObservableCollection<AlertRuleRow> Rules { get; } = [];

    /// <summary>The rules firing now, of every saved connection: shown even with no session open.</summary>
    public ObservableCollection<FiringAlertRow> Firing { get; } = [];

    /// <summary>Whether something is firing.</summary>
    public bool HasFiring => Firing.Count > 0;

    /// <summary>Heading of the firing rules.</summary>
    public string FiringText => Strings.AlertsFiringNow;

    /// <summary>The history.</summary>
    public ObservableCollection<AlertEventRow> Events { get; } = [];

    /// <summary>The connection that is looked at.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>The metric of the new rule.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedMetric;

    /// <summary>The comparator of the new rule.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedComparator;

    /// <summary>The limit of the new rule, as typed.</summary>
    [ObservableProperty]
    private string _thresholdText = string.Empty;

    /// <summary>The window of the new rule in minutes, as typed.</summary>
    [ObservableProperty]
    private string _windowMinutesText = "5";

    /// <summary>The message about the last action.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Page explanation.</summary>
    public string Intro => Strings.AlertsIntro;

    /// <summary>Label of the connection list.</summary>
    public string ConnectionLabel => Strings.MonitorConnection;

    /// <summary>Rules heading.</summary>
    public string RulesText => Strings.AlertsRules;

    /// <summary>History heading.</summary>
    public string HistoryText => Strings.AlertsHistory;

    /// <summary>Whether there is history to show.</summary>
    public bool HasEvents => Events.Count > 0;

    /// <summary>Whether to say that nothing fired yet.</summary>
    public bool HasNoEvents => Events.Count == 0;

    /// <summary>Metric label.</summary>
    public string MetricLabel => Strings.AlertsMetric;

    /// <summary>Condition label.</summary>
    public string ComparatorLabel => Strings.AlertsComparator;

    /// <summary>Limit label.</summary>
    public string ThresholdLabel => Strings.AlertsThreshold;

    /// <summary>Window label.</summary>
    public string WindowLabel => Strings.AlertsWindowMinutes;

    /// <summary>Add button.</summary>
    public string AddText => Strings.AlertsAdd;

    /// <summary>Delete button.</summary>
    public string DeleteText => Strings.AlertsDelete;

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        SelectedMetric ??= Metrics[0];
        SelectedComparator ??= Comparators[0];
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

    partial void OnConnectionChanged(SessionWorkspaceViewModel? value) => _ = RefreshAsync();

    /// <summary>Reloads the rules and the history of the connection.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        var refresh = ++_refresh;
        var firing = await LoadFiringAsync();
        if (refresh != _refresh)
        {
            return; // A newer refresh answers.
        }

        Firing.Clear();
        foreach (var row in firing)
        {
            Firing.Add(row);
        }

        OnPropertyChanged(nameof(HasFiring));
        var connection = Connection;
        Guid? id = connection?.Session.ConnectionId.Value;
        var rules = id is null ? null : await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertRuleDto>>>(uc => uc.ListRulesAsync(id, CancellationToken.None));
        var events = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertEventDto>>>(uc => uc.ListEventsAsync(null, CancellationToken.None)); // every connection, like the status bar
        var names = await LoadNamesAsync();
        if (refresh != _refresh)
        {
            return; // A newer refresh answers: two of them must not fill the lists twice.
        }

        Rules.Clear();
        var history = new List<AlertEventRow>();
        if (rules is { IsSuccess: true })
        {
            foreach (var rule in rules.Value)
            {
                Rules.Add(ToRow(rule));
            }
        }

        if (events.IsSuccess)
        {
            // Only the newest firing of a rule that is still in the status bar can be dismissed.
            var pending = Firing.Select(f => f.RuleId).ToHashSet();
            foreach (var e in events.Value)
            {
                var fired = e.State == "fired";
                var metric = names.TryGetValue(e.ConnectionId, out var name) ? name + ": " + MetricName(e.Metric) : MetricName(e.Metric);
                history.Add(new AlertEventRow(
                    e.AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), metric,
                    fired ? Strings.AlertsEventFired : Strings.AlertsEventResolved, e.Value.ToString("0.##", CultureInfo.CurrentCulture), fired,
                    e.RuleId, fired && pending.Remove(e.RuleId)));
            }
        }

        _history = history;
        ShowPage(PageNumber);
        Status = connection is null
            ? Strings.AlertsNeedConnection
            : rules!.IsFailure ? Messages.Translate(rules.Error!.Message) : (Rules.Count == 0 ? Strings.AlertsNone : null);
    }

    [RelayCommand]
    private void GoToPage(int page) => ShowPage(page);

    private void ShowPage(int page)
    {
        PageCount = Math.Max(1, (_history.Count + PageSize - 1) / PageSize);
        PageNumber = Math.Clamp(page, 1, PageCount);
        Events.Clear();
        foreach (var row in _history.Skip((PageNumber - 1) * PageSize).Take(PageSize))
        {
            Events.Add(row);
        }

        OnPropertyChanged(nameof(HasEvents));
        OnPropertyChanged(nameof(HasNoEvents));
    }

    private static bool IsShown(AlertRuleDto rule) => rule.Enabled && rule.Firing && !rule.Dismissed;

    private async Task<Dictionary<Guid, string>> LoadNamesAsync()
    {
        var profiles = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(uc => uc.ExecuteAsync(CancellationToken.None));
        return profiles.IsSuccess ? profiles.Value.ToDictionary(p => p.Id, p => p.Name) : [];
    }

    [RelayCommand]
    private async Task DismissAsync(Guid ruleId)
    {
        var dismissed = await useCases.RunAsync<IAlertUseCases, Result<Unit>>(uc => uc.DismissAsync(ruleId, CancellationToken.None));
        await RefreshAsync();
        if (dismissed.IsFailure)
        {
            Status = Messages.Translate(dismissed.Error!.Message);
            UserNotices.Post(true, Status);
        }
    }

    private async Task<IReadOnlyList<FiringAlertRow>> LoadFiringAsync()
    {
        var rules = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertRuleDto>>>(uc => uc.ListRulesAsync(null, CancellationToken.None));
        if (rules.IsFailure || !rules.Value.Any(IsShown))
        {
            return [];
        }

        var events = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertEventDto>>>(uc => uc.ListEventsAsync(null, CancellationToken.None));
        var profiles = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(uc => uc.ExecuteAsync(CancellationToken.None));
        return rules.Value.Where(IsShown).Select(rule =>
        {
            var name = profiles.IsSuccess ? profiles.Value.FirstOrDefault(p => p.Id == rule.ConnectionId)?.Name : null;
            var fired = events.IsSuccess ? events.Value.FirstOrDefault(e => e.RuleId == rule.Id && e.State == "fired") : null;
            var detail = fired is null
                ? string.Empty
                : Strings.Format(Strings.AlertsFiringSince, fired.AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), fired.Value.ToString("0.##", CultureInfo.CurrentCulture));
            var text = ToRow(rule).Text;
            return new FiringAlertRow(name is null ? text : name + ": " + text, detail, rule.Id);
        }).ToArray();
    }

    private bool CanAdd() => Connection is not null;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        if (Connection is not { } connection || SelectedMetric is null || SelectedComparator is null)
        {
            return;
        }

        if (!TryNumber(ThresholdText, out var threshold) || !TryNumber(WindowMinutesText, out var minutes))
        {
            Status = Strings.AlertsInvalidNumber;
            UserNotices.Post(true, Status);
            return;
        }

        var request = new CreateAlertRuleRequest(connection.Session.ConnectionId.Value, SelectedMetric.Value, SelectedComparator.Value, threshold, (int)Math.Round(minutes * 60));
        var created = await useCases.RunAsync<IAlertUseCases, Result<AlertRuleDto>>(uc => uc.CreateRuleAsync(request, CancellationToken.None));
        await RefreshAsync();
        if (created.IsFailure)
        {
            Status = Messages.Translate(created.Error!.Message);
            UserNotices.Post(true, Status);
        }
    }

    [RelayCommand]
    private async Task ToggleAsync(AlertRuleRow? row)
    {
        if (row is null)
        {
            return;
        }

        await useCases.RunAsync<IAlertUseCases, Result<Unit>>(uc => uc.SetEnabledAsync(row.Id, !row.Enabled, CancellationToken.None));
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task SilenceAsync(AlertRuleRow? row)
    {
        if (row is null)
        {
            return;
        }

        await useCases.RunAsync<IAlertUseCases, Result<Unit>>(uc => uc.SilenceAsync(row.Id, row.Silenced ? null : TimeSpan.FromHours(1), CancellationToken.None));
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task DeleteAsync(AlertRuleRow? row)
    {
        if (row is null)
        {
            return;
        }

        await useCases.RunAsync<IAlertUseCases, Result<Unit>>(uc => uc.DeleteRuleAsync(row.Id, CancellationToken.None));
        await RefreshAsync();
    }

    private static bool TryNumber(string text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        && double.IsFinite(value) && value >= (value < 0 ? double.MinValue : 0);

    private string MetricName(string metric) => Metrics.FirstOrDefault(m => m.Value == metric)?.Label ?? metric;

    private AlertRuleRow ToRow(AlertRuleDto rule)
    {
        var silenced = rule.SilencedUntilUtc is { } until && until > DateTimeOffset.UtcNow;
        var state = !rule.Enabled ? Strings.AlertsStateOff : rule.Firing ? Strings.AlertsStateFiring : Strings.AlertsStateOk;
        if (silenced)
        {
            state += ", " + Strings.Format(Strings.AlertsSilencedUntil, rule.SilencedUntilUtc!.Value.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
        }

        var text = Strings.Format(
            Strings.AlertsRuleText, MetricName(rule.Metric), rule.Comparator == "gt" ? Strings.AlertsGreater : Strings.AlertsLess,
            rule.Threshold.ToString("0.##", CultureInfo.CurrentCulture), (rule.WindowSeconds / 60.0).ToString("0.##", CultureInfo.CurrentCulture));
        return new AlertRuleRow(rule.Id, text, state, rule.Enabled, silenced);
    }
}
