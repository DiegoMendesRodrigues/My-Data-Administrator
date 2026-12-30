using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Audit;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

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
    public string Outcome => OutcomeText.Of(Entry.Outcome);

    /// <summary>Whether it did not succeed.</summary>
    public bool IsProblem => Entry.Outcome != "Succeeded";

    /// <summary>The operation, in words.</summary>
    public string Operation => Entry.Operation switch
    {
        "query.execute" => Strings.OpQuery,
        "data.edit" => Strings.OpDataEdit,
        "data.import" => Strings.OpDataImport,
        "data.transfer" => Strings.OpDataTransfer,
        "data.transfer.replace" => Strings.OpDataTransferReplace,
        "data.transfer.undo" => Strings.OpDataTransferUndo,
        "schema.sync" => Strings.OpSchemaSync,
        "admin.table.create" => Strings.OpTableCreate,
        "admin.table.rename" => Strings.OpTableRename,
        "admin.table.truncate" => Strings.OpTableTruncate,
        "admin.vacuum.table" => Strings.VacuumTable,
        "admin.vacuum.database" => Strings.VacuumDatabase,
        "admin.table.drop" => Strings.OpTableDrop,
        "admin.index.create" => Strings.OpIndexCreate,
        "admin.index.drop" => Strings.OpIndexDrop,
        "monitor.kill_session" => Strings.OpKillSession,
        "backup.run" => Strings.OpBackup,
        "backup.restore" => Strings.OpRestore,
        "ai.send" => Strings.OpAiSend,
        _ => Entry.Operation,
    };

    /// <summary>The table, object or server it was about.</summary>
    public string Target => Entry.Target ?? string.Empty;

    /// <summary>What kind of command it was and how it was let through, in words.</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            var reason = Fact("reason");
            if (reason == "destructive")
            {
                parts.Add(Strings.AuditDestructive);
            }
            else if (Fact("intent") is { } intent)
            {
                parts.Add(intent switch
                {
                    "Read" => Strings.AuditRead,
                    "Write" => Strings.AuditWrite,
                    "SchemaChange" => Strings.AuditSchema,
                    "Administrative" => Strings.AuditAdmin,
                    _ => Strings.AuditUnknown,
                });
            }

            var confirmed = string.Equals(Fact("confirmed"), "true", StringComparison.OrdinalIgnoreCase);
            switch (Fact("decision"))
            {
                case "Block":
                    parts.Add(reason == "read_only" ? Strings.AuditBlockedReadOnly : Strings.AuditBlocked);
                    break;
                case "Allow":
                    parts.Add(Strings.AuditAllowed);
                    break;
                case { } decision when decision.StartsWith("Confirm", StringComparison.Ordinal):
                    parts.Add(confirmed ? Strings.AuditConfirmed : Strings.AuditNeededConfirmation);
                    break;
            }

            if (Fact("environment") is { } environment)
            {
                parts.Add(Strings.Format(Strings.AuditEnvironment, environment switch
                {
                    "Local" => Strings.EnvironmentLocal,
                    "Development" => Strings.EnvironmentDevelopment,
                    "Test" => Strings.EnvironmentTest,
                    "Staging" => Strings.EnvironmentStaging,
                    "Production" => Strings.EnvironmentProduction,
                    "Cloud" => Strings.EnvironmentCloud,
                    _ => Strings.EnvironmentOther,
                }));
            }

            if (Fact("statements") is { } statements)
            {
                parts.Add(statements == "1" ? Strings.AuditOneStatement : Strings.Format(Strings.AuditStatements, statements));
            }

            if (Fact("errorCode") is { Length: > 0 } code)
            {
                parts.Add(Strings.Format(Strings.AuditError, code));
            }

            return string.Join(" · ", parts);
        }
    }

    private string? Fact(string key) => Entry.Details.FirstOrDefault(d => d.Key == key).Value;

    /// <summary>Facts kept with the event, on one line (never SQL or values).</summary>
    public string Details => string.Join(" · ", Entry.Details.Select(d => $"{d.Key}={d.Value}"));
}

/// <summary>
/// The audit trail page (RN-MDA-009, ADR-MDA-016): filters, the switch and the retention, with the explanation
/// of what is kept. Events never hold SQL text or values.
/// </summary>
public sealed partial class AuditViewModel(IUseCaseRunner useCases) : PageViewModel
{
    private const int PageSize = 50;

    private readonly ConnectionChoices _choices = new(useCases);
    private bool _loadingChoices;

    /// <inheritdoc />
    public override string Title => Strings.NavAudit;

    /// <summary>Events, newest first.</summary>
    public ObservableCollection<AuditEntryViewModel> Entries { get; } = [];

    /// <summary>"All connections" and every saved connection.</summary>
    public ObservableCollection<ChoiceItem> ConnectionChoices => _choices.Items;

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
        var filter = new AuditFilter(SelectedConnectionId, SelectedOutcome is { Value.Length: > 0 } o ? o.Value : null);
        var counted = await useCases.RunAsync<IAuditUseCases, Result<int>>(uc => uc.CountAsync(filter, CancellationToken.None));
        var pages = counted.IsSuccess ? Math.Max(1, (counted.Value + PageSize - 1) / PageSize) : 1;
        page = Math.Clamp(page, 1, pages); // The last row of the last page may be gone.
        var result = counted.IsFailure
            ? Result<IReadOnlyList<AuditEventDto>>.Failure(counted.Error)
            : await useCases.RunAsync<IAuditUseCases, Result<IReadOnlyList<AuditEventDto>>>(
                uc => uc.ListAsync(filter, (page - 1) * PageSize, PageSize, CancellationToken.None));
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
            Show(Strings.Format(Strings.AuditActionFailed, Messages.Translate(result.Error.Message)), error: true);
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }

        PageNumber = page;
        PageCount = pages;
        HasNextPage = page < pages;
        foreach (var entry in result.Value)
        {
            Entries.Add(new AuditEntryViewModel(entry, _choices.NameOf(entry.ConnectionId)));
        }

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
            Show(Strings.Format(Strings.AuditActionFailed, Messages.Translate(result.Error.Message)), error: true);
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
            Show(Strings.Format(Strings.AuditActionFailed, Messages.Translate(result.Error.Message)), error: true);
            return;
        }

        await ReloadAsync();
        Show(Strings.AuditSaved, error: false);
    }

    private void Show(string message, bool error)
    {
        StatusIsError = error;
        Status = message;
        UserNotices.Post(error, message);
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
    /// <summary>Column header.</summary>
    public string WhenHeader => Strings.ColWhen;

    /// <summary>Column header.</summary>
    public string ConnectionHeader => Strings.ColConnection;

    /// <summary>Column header.</summary>
    public string OperationHeader => Strings.ColOperation;

    /// <summary>Column header.</summary>
    public string TargetHeader => Strings.ColTarget;

    /// <summary>Column header.</summary>
    public string ResultHeader => Strings.ColResult;

    /// <summary>Column header.</summary>
    public string DetailsHeader => Strings.ColDetails;

    /// <summary>Heading of the list.</summary>
    public string EventsTitle => Strings.AuditEventsTitle;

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
