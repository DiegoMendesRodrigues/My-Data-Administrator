using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.Audit;

/// <summary>One line of the audit trail.</summary>
public sealed class AuditEntryViewModel(AuditEventDto entry, string connectionName) : ViewModelBase
{
    /// <summary>The event.</summary>
    public AuditEventDto Entry { get; } = entry;

    /// <summary>Name of the connection it ran on.</summary>
    public string ConnectionName { get; } = connectionName;

    /// <summary>When it happened, in local time.</summary>
    public string When => Entry.OccurredAtUtc.ToLocalTime().ToString("g", Strings.Culture ?? System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>Operation and target.</summary>
    public string What => string.IsNullOrEmpty(Entry.Target) ? Entry.Operation : $"{Entry.Operation}: {Entry.Target}";

    /// <summary>The outcome, localized.</summary>
    public string Outcome => AuditViewModel.OutcomeLabel(Entry.Outcome);

    /// <summary>Whether it did not succeed.</summary>
    public bool IsProblem => Entry.Outcome != "Succeeded";

    /// <summary>Facts kept with the event, on one line (never SQL or values).</summary>
    public string Details => string.Join(" · ", Entry.Details.Select(d => $"{d.Key}={d.Value}"));
}

/// <summary>
/// The audit trail page (RN-MDA-009, ADR-MDA-016): filters, the switch and the retention, with the explanation
/// of what is kept. Events never hold SQL text or values.
/// </summary>
public sealed partial class AuditViewModel(IUseCaseRunner useCases) : PageViewModel
{
    private const int PageSize = 100;

    private readonly Dictionary<Guid, string> _names = [];
    private bool _loadingChoices;

    /// <inheritdoc />
    public override string Title => Strings.NavAudit;

    /// <summary>Events, newest first.</summary>
    public ObservableCollection<AuditEntryViewModel> Entries { get; } = [];

    /// <summary>"All connections" and every saved connection.</summary>
    public ObservableCollection<ChoiceItem> ConnectionChoices { get; } = [];

    /// <summary>Selected connection filter; the value is empty for all.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedConnection;

    /// <summary>Outcome filters.</summary>
    public IReadOnlyList<ChoiceItem> Outcomes { get; } =
    [
        new(string.Empty, Strings.AuditAllOutcomes),
        new("Succeeded", Strings.HistoryOutcomeSucceeded),
        new("Failed", Strings.HistoryOutcomeFailed),
        new("Cancelled", Strings.HistoryOutcomeCancelled),
        new("Blocked", Strings.HistoryOutcomeBlocked),
    ];

    /// <summary>Selected outcome filter.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedOutcome;

    /// <summary>Whether events are recorded.</summary>
    [ObservableProperty]
    private bool _enabled = true;

    /// <summary>Days an event is kept.</summary>
    [ObservableProperty]
    private decimal? _retentionDays = 7;

    /// <summary>Most events kept.</summary>
    [ObservableProperty]
    private decimal? _maxEntries = 1_500;

    /// <summary>Whether another page may exist.</summary>
    [ObservableProperty]
    private bool _canLoadMore;

    /// <summary>Whether the clear confirmation is showing.</summary>
    [ObservableProperty]
    private bool _isConfirmingClear;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether there is nothing to show.</summary>
    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Localized outcome label.</summary>
    internal static string OutcomeLabel(string outcome) => outcome switch
    {
        "Succeeded" => Strings.HistoryOutcomeSucceeded,
        "Failed" => Strings.HistoryOutcomeFailed,
        "Cancelled" => Strings.HistoryOutcomeCancelled,
        "Blocked" => Strings.HistoryOutcomeBlocked,
        var other => other,
    };

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        SelectedOutcome ??= Outcomes[0];
        await LoadChoicesAsync();
        await LoadSettingsAsync();
        await ReloadAsync();
    }

    partial void OnSelectedConnectionChanged(ChoiceItem? value)
    {
        IsConfirmingClear = false;
        if (!_loadingChoices)
        {
            _ = ReloadAsync();
        }
    }

    partial void OnSelectedOutcomeChanged(ChoiceItem? value)
    {
        if (!_loadingChoices)
        {
            _ = ReloadAsync();
        }
    }

    private int _reload;

    private Guid? SelectedConnectionId => SelectedConnection is { Value.Length: > 0 } c && Guid.TryParse(c.Value, out var id) ? id : null;

    private async Task LoadChoicesAsync()
    {
        _loadingChoices = true;
        try
        {
            var result = await useCases.RunAsync<IListConnectionsUseCase, Result<IReadOnlyList<ConnectionProfileDto>>>(
                uc => uc.ExecuteAsync(CancellationToken.None));
            var keep = SelectedConnection?.Value ?? string.Empty;
            ConnectionChoices.Clear();
            _names.Clear();
            ConnectionChoices.Add(new ChoiceItem(string.Empty, Strings.HistoryAllConnections));
            if (result.IsSuccess)
            {
                foreach (var profile in result.Value.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    _names[profile.Id] = profile.Name;
                    ConnectionChoices.Add(new ChoiceItem(profile.Id.ToString(), profile.Name));
                }
            }

            SelectedConnection = ConnectionChoices.FirstOrDefault(c => c.Value == keep) ?? ConnectionChoices[0];
        }
        finally
        {
            _loadingChoices = false;
        }
    }

    private async Task LoadSettingsAsync()
    {
        var result = await useCases.RunAsync<IAuditUseCases, Result<AuditSettingsDto>>(uc => uc.GetSettingsAsync(CancellationToken.None));
        if (result.IsFailure)
        {
            return;
        }

        Enabled = result.Value.Enabled;
        RetentionDays = result.Value.RetentionDays;
        MaxEntries = result.Value.MaxEntries;
    }

    /// <summary>Reloads the first page.</summary>
    private Task ReloadAsync() => LoadPageAsync(reset: true);

    /// <summary>Adds the next page.</summary>
    [RelayCommand]
    private Task LoadMoreAsync() => LoadPageAsync(reset: false);

    private async Task LoadPageAsync(bool reset)
    {
        if (reset)
        {
            // Until the first page answers there is nothing to continue.
            _reload++;
            CanLoadMore = false;
        }

        var reload = _reload;
        var skip = reset ? 0 : Entries.Count;
        var filter = new AuditFilter(SelectedConnectionId, SelectedOutcome is { Value.Length: > 0 } o ? o.Value : null);
        var result = await useCases.RunAsync<IAuditUseCases, Result<IReadOnlyList<AuditEventDto>>>(
            uc => uc.ListAsync(filter, skip, PageSize, CancellationToken.None));
        if (reload != _reload)
        {
            return; // The filter changed meanwhile: a newer list is on the way.
        }

        if (reset)
        {
            Entries.Clear();
        }

        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.AuditActionFailed, result.Error.Message), error: true);
            CanLoadMore = false;
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }

        foreach (var entry in result.Value)
        {
            var name = entry.ConnectionId is { } id && _names.TryGetValue(id, out var n) ? n : Strings.HistoryDeletedConnection;
            Entries.Add(new AuditEntryViewModel(entry, name));
        }

        CanLoadMore = result.Value.Count == PageSize;
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Asks to confirm clearing.</summary>
    [RelayCommand]
    private void AskClear() => IsConfirmingClear = true;

    /// <summary>Gives up clearing.</summary>
    [RelayCommand]
    private void CancelClear() => IsConfirmingClear = false;

    /// <summary>Clears the events of the selected connection, or all of them.</summary>
    [RelayCommand]
    private async Task ConfirmClearAsync()
    {
        IsConfirmingClear = false;
        var connection = SelectedConnectionId;
        var result = await useCases.RunAsync<IAuditUseCases, Result<int>>(uc => uc.ClearAsync(connection, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.AuditActionFailed, result.Error.Message), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.Format(Strings.AuditCleared, result.Value), error: false);
    }

    /// <summary>Saves the switch and the retention; the retention applies right away.</summary>
    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var settings = new AuditSettingsDto(Enabled, (int)(RetentionDays ?? 0), (int)(MaxEntries ?? 0));
        var result = await useCases.RunAsync<IAuditUseCases, Result<Unit>>(uc => uc.SaveSettingsAsync(settings, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.AuditActionFailed, result.Error.Message), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.AuditSaved, error: false);
    }

    private void Show(string message, bool error)
    {
        StatusIsError = error;
        Status = message;
    }

    /// <summary>Label.</summary>
    public string ConnectionLabel => Strings.HistoryConnectionLabel;

    /// <summary>Label.</summary>
    public string OutcomeLabelText => Strings.AuditOutcomeLabel;

    /// <summary>Label.</summary>
    public string EmptyText => Strings.AuditEmpty;

    /// <summary>Label.</summary>
    public string ClearText => Strings.HistoryClear;

    /// <summary>Label.</summary>
    public string ClearConfirmText => Strings.AuditClearConfirm;

    /// <summary>Label.</summary>
    public string ConfirmText => Strings.HistoryConfirm;

    /// <summary>Label.</summary>
    public string CancelText => Strings.HistoryCancel;

    /// <summary>Label.</summary>
    public string LoadMoreText => Strings.HistoryLoadMore;

    /// <summary>Label.</summary>
    public string SettingsTitle => Strings.AuditSettingsTitle;

    /// <summary>Label.</summary>
    public string EnabledText => Strings.AuditEnabled;

    /// <summary>Label.</summary>
    public string RetentionLabel => Strings.HistoryRetentionDays;

    /// <summary>Label.</summary>
    public string MaxEntriesLabel => Strings.AuditMaxEntries;

    /// <summary>Label.</summary>
    public string SaveText => Strings.HistorySave;

    /// <summary>What the trail keeps and never keeps (ADR-MDA-016).</summary>
    public string Explanation => Strings.AuditExplanation;
}
