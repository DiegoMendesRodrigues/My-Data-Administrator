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
public sealed record AlertEventRow(string When, string Metric, string State, string Value, bool Fired);

/// <summary>A rule that is firing now, whatever its connection.</summary>
/// <param name="Text">Connection and what the rule says.</param>
/// <param name="Detail">Since when and with which value.</param>
public sealed record FiringAlertRow(string Text, string Detail);

/// <summary>The Alerts page (RF-MDA-053, ADR-MDA-045): local rules on the metric history, their state and history.</summary>
public sealed partial class AlertsViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private int _refresh;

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
        if (Connection is not { } connection)
        {
            Rules.Clear();
            Events.Clear();
            OnPropertyChanged(nameof(HasEvents));
            OnPropertyChanged(nameof(HasNoEvents));
            Status = Strings.AlertsNeedConnection;
            return;
        }

        var id = connection.Session.ConnectionId.Value;
        var rules = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertRuleDto>>>(uc => uc.ListRulesAsync(id, CancellationToken.None));
        var events = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertEventDto>>>(uc => uc.ListEventsAsync(id, CancellationToken.None));
        if (refresh != _refresh)
        {
            return; // A newer refresh answers: two of them must not fill the lists twice.
        }

        Rules.Clear();
        Events.Clear();
        if (rules.IsSuccess)
        {
            foreach (var rule in rules.Value)
            {
                Rules.Add(ToRow(rule));
            }
        }

        if (events.IsSuccess)
        {
            foreach (var e in events.Value)
            {
                var fired = e.State == "fired";
                Events.Add(new AlertEventRow(
                    e.AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), MetricName(e.Metric),
                    fired ? Strings.AlertsEventFired : Strings.AlertsEventResolved, e.Value.ToString("0.##", CultureInfo.CurrentCulture), fired));
            }
        }

        OnPropertyChanged(nameof(HasEvents));
        OnPropertyChanged(nameof(HasNoEvents));
        Status = rules.IsFailure ? rules.Error!.Message : (Rules.Count == 0 ? Strings.AlertsNone : null);
    }

    private async Task<IReadOnlyList<FiringAlertRow>> LoadFiringAsync()
    {
        var rules = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertRuleDto>>>(uc => uc.ListRulesAsync(null, CancellationToken.None));
        if (rules.IsFailure || !rules.Value.Any(r => r.Firing))
        {
            return [];
        }

        var events = await useCases.RunAsync<IAlertUseCases, Result<IReadOnlyList<AlertEventDto>>>(uc => uc.ListEventsAsync(null, CancellationToken.None));
        var profiles = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(uc => uc.ExecuteAsync(CancellationToken.None));
        return rules.Value.Where(r => r.Firing).Select(rule =>
        {
            var name = profiles.IsSuccess ? profiles.Value.FirstOrDefault(p => p.Id == rule.ConnectionId)?.Name : null;
            var fired = events.IsSuccess ? events.Value.FirstOrDefault(e => e.RuleId == rule.Id && e.State == "fired") : null;
            var detail = fired is null
                ? string.Empty
                : Strings.Format(Strings.AlertsFiringSince, fired.AtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), fired.Value.ToString("0.##", CultureInfo.CurrentCulture));
            var text = ToRow(rule).Text;
            return new FiringAlertRow(name is null ? text : name + ": " + text, detail);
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
            Status = created.Error!.Message;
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
