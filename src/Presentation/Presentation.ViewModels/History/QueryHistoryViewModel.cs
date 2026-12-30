using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.History;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.History;

/// <summary>
/// The SQL history page (RF-MDA-025, ADR-MDA-006): filter by connection, open an entry in the editor
/// without running it, delete, clear, and the mode and retention with their explanation.
/// </summary>
public sealed partial class QueryHistoryViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces) : PageViewModel
{
    private const int PageSize = 50;

    private readonly ConnectionChoices _choices = new(useCases);
    private bool _loadingChoices;

    /// <inheritdoc />
    public override string Title => Strings.NavHistory;

    /// <summary>Entries of the selected connection, newest first.</summary>
    public ObservableCollection<HistoryEntryViewModel> Entries { get; } = [];

    /// <summary>"All connections" and every saved connection.</summary>
    public ObservableCollection<ChoiceItem> ConnectionChoices => _choices.Items;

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

    /// <summary>The page being shown, from 1.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    private int _pageNumber = 1;

    /// <summary>Whether there is a page after this one.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private bool _hasNextPage;

    /// <summary>How many pages the list has, at least one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaging))]
    private int _pageCount = 1;

    /// <summary>Whether the list spans more than one page.</summary>
    public bool HasPaging => PageCount > 1;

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

    private Guid? SelectedConnectionId => Infrastructure.ConnectionChoices.IdOf(SelectedConnection);

    private async Task LoadChoicesAsync()
    {
        _loadingChoices = true;
        try
        {
            SelectedConnection = await _choices.ReloadAsync(() => SelectedConnection);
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
    private Task ReloadAsync() => LoadPageAsync(1);

    [RelayCommand(CanExecute = nameof(HasPreviousPage))]
    private Task PreviousPageAsync() => LoadPageAsync(PageNumber - 1);

    private bool HasPreviousPage() => PageNumber > 1;

    [RelayCommand]
    private Task GoToPageAsync(int page) => page == PageNumber ? Task.CompletedTask : LoadPageAsync(page);

    [RelayCommand(CanExecute = nameof(HasNextPage))]
    private Task NextPageAsync() => LoadPageAsync(PageNumber + 1);

    private async Task LoadPageAsync(int page)
    {
        var reload = ++_reload;
        var connection = SelectedConnectionId;
        var counted = await useCases.RunAsync<IQueryHistoryUseCases, Result<int>>(uc => uc.CountAsync(connection, CancellationToken.None));
        var pages = counted.IsSuccess ? Math.Max(1, (counted.Value + PageSize - 1) / PageSize) : 1;
        page = Math.Clamp(page, 1, pages); // The last row of the last page may be gone.
        var result = counted.IsFailure
            ? Result<IReadOnlyList<QueryHistoryEntryDto>>.Failure(counted.Error)
            : await useCases.RunAsync<IQueryHistoryUseCases, Result<IReadOnlyList<QueryHistoryEntryDto>>>(
                uc => uc.ListAsync(connection, (page - 1) * PageSize, PageSize, CancellationToken.None));
        if (reload != _reload)
        {
            return; // The filter changed meanwhile: a newer list is on the way.
        }

        Entries.Clear();
        if (result.IsFailure)
        {
            PageNumber = 1;
            PageCount = 1;
            HasNextPage = false;
            Show(Strings.Format(Strings.HistoryLoadFailed, Messages.Translate(result.Error.Message)), error: true);
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }

        PageNumber = page;
        PageCount = pages;
        HasNextPage = page < pages;
        foreach (var entry in result.Value)
        {
            Entries.Add(new HistoryEntryViewModel(entry, _choices.NameOf(entry.ConnectionId), this));
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    internal async Task DeleteAsync(HistoryEntryViewModel item)
    {
        var result = await useCases.RunAsync<IQueryHistoryUseCases, Result<Unit>>(
            uc => uc.DeleteEntryAsync(item.Entry.Id, CancellationToken.None));
        if (result.IsFailure)
        {
            Show(Strings.Format(Strings.HistoryActionFailed, Messages.Translate(result.Error.Message)), error: true);
            return;
        }

        await LoadPageAsync(PageNumber);
    }

    /// <summary>
    /// Opens the text in a new tab of the entry's connection and shows that workspace; it is never executed
    /// from here. Without an open session for the connection there is nowhere to put it.
    /// </summary>
    internal void OpenInEditor(HistoryEntryViewModel item)
    {
        var workspace = workspaces.Workspaces
            .Where(w => w.Profile.Id == item.Entry.ConnectionId)
            .OrderBy(w => w.OpenedDatabase is not null)
            .FirstOrDefault();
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
            Show(Strings.Format(Strings.HistoryActionFailed, Messages.Translate(result.Error.Message)), error: true);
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
            Show(Strings.Format(Strings.HistoryActionFailed, Messages.Translate(result.Error.Message)), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.HistorySaved, error: false);
    }

    private void Show(string message, bool error)
    {
        StatusIsError = error;
        Status = message;
        UserNotices.Post(error, message);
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
    /// <summary>Column header.</summary>
    public string WhenHeader => Strings.ColWhen;

    /// <summary>Column header.</summary>
    public string ConnectionHeader => Strings.ColConnection;

    /// <summary>Column header.</summary>
    public string CommandHeader => Strings.ColCommand;

    /// <summary>Column header.</summary>
    public string ResultHeader => Strings.ColResult;

    /// <summary>Column header.</summary>
    public string DurationHeader => Strings.ColDuration;

    /// <summary>Column header.</summary>
    public string ActionsHeader => Strings.ColActions;

    /// <summary>Heading of the list.</summary>
    public string EntriesTitle => Strings.HistoryEntriesTitle;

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
