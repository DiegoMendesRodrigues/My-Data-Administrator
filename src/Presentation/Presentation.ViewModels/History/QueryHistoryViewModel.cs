using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Connections;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.History;

/// <summary>
/// The SQL history page (RF-MDA-025, ADR-MDA-006): filter by connection, open an entry in the editor
/// without running it, delete, clear, and the mode and retention with their explanation.
/// </summary>
public sealed partial class QueryHistoryViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private const int PageSize = 100;

    private readonly Dictionary<Guid, string> _names = [];
    private bool _loadingChoices;

    /// <inheritdoc />
    public override string Title => Strings.NavHistory;

    /// <summary>Entries of the selected connection, newest first.</summary>
    public ObservableCollection<HistoryEntryViewModel> Entries { get; } = [];

    /// <summary>"All connections" and every saved connection.</summary>
    public ObservableCollection<ChoiceItem> ConnectionChoices { get; } = [];

    /// <summary>The selected filter; the value is empty for all connections.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedConnection;

    /// <summary>Modes, with a localized label.</summary>
    public IReadOnlyList<ChoiceItem> Modes { get; } =
    [
        new("Full", Strings.HistoryModeFull),
        new("MetadataOnly", Strings.HistoryModeMetadataOnly),
        new("Off", Strings.HistoryModeOff),
    ];

    /// <summary>The selected mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeHelp))]
    private ChoiceItem? _selectedMode;

    /// <summary>What the selected mode keeps (ADR-MDA-006 requires the user to see it).</summary>
    public string ModeHelp => SelectedMode?.Value switch
    {
        "MetadataOnly" => Strings.HistoryModeMetadataOnlyHelp,
        "Off" => Strings.HistoryModeOffHelp,
        _ => Strings.HistoryModeFullHelp,
    };

    /// <summary>Days an entry is kept.</summary>
    [ObservableProperty]
    private decimal? _retentionDays = 90;

    /// <summary>Most entries kept.</summary>
    [ObservableProperty]
    private decimal? _maxEntries = 10_000;

    /// <summary>Whether another page may exist.</summary>
    [ObservableProperty]
    private bool _canLoadMore;

    /// <summary>Whether the clear confirmation is showing.</summary>
    [ObservableProperty]
    private bool _isConfirmingClear;

    /// <summary>Whether there is nothing to show.</summary>
    public bool IsEmpty => Entries.Count == 0 && !HasError;

    /// <summary>Message of the last action.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether the last message is an error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _statusIsError;

    /// <summary>Whether a message is showing.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether the message is an error.</summary>
    public bool HasError => HasStatus && StatusIsError;

    /// <summary>Text asking to confirm the clear.</summary>
    public string ClearConfirmText => Strings.Format(Strings.HistoryClearConfirm, SelectedConnection is { Value.Length: > 0 } c ? c.Label : Strings.HistoryAllConnections.ToLowerInvariant());

    /// <inheritdoc />
    public override async Task OnNavigatedToAsync()
    {
        await LoadChoicesAsync();
        await LoadSettingsAsync();
        await ReloadAsync();
    }

    partial void OnSelectedConnectionChanged(ChoiceItem? value)
    {
        IsConfirmingClear = false;
        OnPropertyChanged(nameof(ClearConfirmText));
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
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<QueryHistorySettingsDto>>(
            uc => uc.GetSettingsAsync(CancellationToken.None));
        if (result.IsFailure)
        {
            return;
        }

        SelectedMode = Modes.FirstOrDefault(m => m.Value == result.Value.Mode) ?? Modes[0];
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
        var connection = SelectedConnectionId;
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<IReadOnlyList<QueryHistoryEntryDto>>>(
            uc => uc.ListAsync(connection, skip, PageSize, CancellationToken.None));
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
            Show(Strings.Format(Strings.HistoryLoadFailed, result.Error.Message), error: true);
            CanLoadMore = false;
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }

        foreach (var entry in result.Value)
        {
            Entries.Add(new HistoryEntryViewModel(entry, NameOf(entry.ConnectionId), this));
        }

        CanLoadMore = result.Value.Count == PageSize;
        OnPropertyChanged(nameof(IsEmpty));
    }

    private string NameOf(Guid? connectionId) =>
        connectionId is { } id && _names.TryGetValue(id, out var name) ? name : Strings.HistoryDeletedConnection;

    internal async Task DeleteAsync(HistoryEntryViewModel item)
    {
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<Unit>>(
            uc => uc.DeleteEntryAsync(item.Entry.Id, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.HistoryActionFailed, result.Error.Message), error: true);
            return;
        }

        Entries.Remove(item);
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>
    /// Opens the text in a new tab of the entry's connection and shows that workspace; it is never executed
    /// from here. Without an open session for the connection there is nowhere to put it.
    /// </summary>
    internal void OpenInEditor(HistoryEntryViewModel item)
    {
        var workspace = workspaces.Workspaces.FirstOrDefault(w => w.Profile.Id == item.Entry.ConnectionId);
        if (workspace is null || item.Entry.SqlText is not { } text)
        {
            Show(Strings.Format(Strings.HistoryNoSession, item.ConnectionName), error: true);
            return;
        }

        workspace.OpenInNewTab(text);
        workspaces.Activate(workspace);
        Show(Strings.Format(Strings.HistoryOpened, item.ConnectionName), error: false);
    }

    /// <summary>Asks to confirm clearing the selected connection's history (or all).</summary>
    [RelayCommand]
    private void AskClear()
    {
        OnPropertyChanged(nameof(ClearConfirmText));
        IsConfirmingClear = true;
    }

    /// <summary>Gives up clearing.</summary>
    [RelayCommand]
    private void CancelClear() => IsConfirmingClear = false;

    /// <summary>Clears the history of the selected connection, or all of it.</summary>
    [RelayCommand]
    private async Task ConfirmClearAsync()
    {
        IsConfirmingClear = false;
        var connection = SelectedConnectionId;
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<int>>(
            uc => uc.ClearAsync(connection, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.HistoryActionFailed, result.Error.Message), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.Format(Strings.HistoryCleared, result.Value), error: false);
    }

    /// <summary>Saves the mode and retention; the retention applies right away.</summary>
    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var settings = new QueryHistorySettingsDto(
            SelectedMode?.Value ?? "Full", (int)(RetentionDays ?? 0), (int)(MaxEntries ?? 0));
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<Unit>>(
            uc => uc.SaveSettingsAsync(settings, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.HistoryActionFailed, result.Error.Message), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.HistorySaved, error: false);
    }

    private void Show(string message, bool error)
    {
        StatusIsError = error;
        Status = message;
    }

    /// <summary>Localized texts for the view.</summary>
    public string ConnectionLabel => Strings.HistoryConnectionLabel;

    /// <summary>Localized texts for the view.</summary>
    public string EmptyText => Strings.HistoryEmpty;

    /// <summary>Localized texts for the view.</summary>
    public string OpenText => Strings.HistoryOpen;

    /// <summary>Localized texts for the view.</summary>
    public string DeleteText => Strings.HistoryDelete;

    /// <summary>Localized texts for the view.</summary>
    public string ClearText => Strings.HistoryClear;

    /// <summary>Localized texts for the view.</summary>
    public string ConfirmText => Strings.HistoryConfirm;

    /// <summary>Localized texts for the view.</summary>
    public string CancelText => Strings.HistoryCancel;

    /// <summary>Localized texts for the view.</summary>
    public string LoadMoreText => Strings.HistoryLoadMore;

    /// <summary>Localized texts for the view.</summary>
    public string SettingsTitle => Strings.HistorySettingsTitle;

    /// <summary>Localized texts for the view.</summary>
    public string ModeLabel => Strings.HistoryMode;

    /// <summary>Localized texts for the view.</summary>
    public string RetentionLabel => Strings.HistoryRetentionDays;

    /// <summary>Localized texts for the view.</summary>
    public string MaxEntriesLabel => Strings.HistoryMaxEntries;

    /// <summary>Localized texts for the view.</summary>
    public string SaveText => Strings.HistorySave;
}
