using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Search;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Domain.Connections;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Services;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Search;

/// <summary>One kind of object of the search, chosen or not.</summary>
public sealed partial class SearchKindChoice(FoundObjectKind kind, string label) : ObservableObject
{
    /// <summary>The kind.</summary>
    public FoundObjectKind Kind { get; } = kind;

    /// <summary>Its name.</summary>
    public string Label { get; } = label;

    /// <summary>Whether it is searched.</summary>
    [ObservableProperty]
    private bool _isSelected = true;
}

/// <summary>A line of the objects found.</summary>
/// <param name="Object">The object.</param>
/// <param name="Kind">Kind, in words.</param>
/// <param name="Name">Name.</param>
/// <param name="Where">Schema and table.</param>
/// <param name="Note">"found in the definition", or empty.</param>
public sealed record FoundRow(FoundObject Object, string Kind, string Name, string Where, string Note);

/// <summary>A line of the rows found.</summary>
/// <param name="Finding">The finding.</param>
public sealed record FindingRow(DataFindingDto Finding)
{
    /// <summary>Schema and table.</summary>
    public string Table => Finding.Table.Display;

    /// <summary>Column.</summary>
    public string Column => Finding.Column;

    /// <summary>Key of the row.</summary>
    public string Key => Finding.Key;

    /// <summary>Text around the term.</summary>
    public string Snippet => Finding.Snippet;
}

/// <summary>
/// The "Search the database" page (RF-MDA-016, ADR-MDA-074): objects by name or definition and a text in the rows. It only
/// reads; the term and what is found live in the memory of the page.
/// </summary>
public sealed partial class SearchViewModel : PageViewModel
{
    private readonly IUseCaseRunner _useCases;
    private readonly WorkspaceHost _workspaces;
    private DataSearchPlanDto? _plan;

    /// <summary>Creates the page.</summary>
    public SearchViewModel(IUseCaseRunner useCases, WorkspaceHost workspaces)
    {
        _useCases = useCases;
        _workspaces = workspaces;
        Kinds =
        [
            new(FoundObjectKind.Table, Strings.SearchKindTable), new(FoundObjectKind.Column, Strings.SearchKindColumn),
            new(FoundObjectKind.View, Strings.SearchKindView), new(FoundObjectKind.Routine, Strings.SearchKindRoutine),
            new(FoundObjectKind.Index, Strings.SearchKindIndex), new(FoundObjectKind.Trigger, Strings.SearchKindTrigger),
        ];
    }

    /// <summary>Shows the object in the explorer; set by the window.</summary>
    public Func<SessionWorkspaceViewModel, FoundObject, Task<bool>>? Locate { get; set; }

    /// <inheritdoc />
    public override string Title => Strings.NavSearch;

    /// <summary>Open connections (one workspace each).</summary>
    public ObservableCollection<SessionWorkspaceViewModel> Connections => _workspaces.Workspaces;

    /// <summary>The kinds of object.</summary>
    public IReadOnlyList<SearchKindChoice> Kinds { get; }

    /// <summary>Objects found.</summary>
    public ObservableCollection<FoundRow> Objects { get; } = [];

    /// <summary>Rows found.</summary>
    public ObservableCollection<FindingRow> Findings { get; } = [];

    /// <summary>What was not searched in the objects.</summary>
    public ObservableCollection<string> ObjectsLeftOut { get; } = [];

    /// <summary>What was not searched in the data.</summary>
    public ObservableCollection<string> DataLeftOut { get; } = [];

    /// <summary>Schemas of the tables of the plan.</summary>
    public ObservableCollection<string> Schemas { get; } = [];

    /// <summary>The bar of the running search.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>The tab shown: 0 objects, 1 data.</summary>
    [ObservableProperty]
    private int _selectedTab;

    /// <summary>The connection searched.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchObjectsCommand), nameof(PrepareCommand), nameof(SearchDataCommand), nameof(SearchInDataCommand))]
    private SessionWorkspaceViewModel? _connection;

    /// <summary>Text to look for.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchObjectsCommand), nameof(PrepareCommand), nameof(SearchDataCommand), nameof(SearchInDataCommand))]
    private string _term = string.Empty;

    /// <summary>Whether definitions are searched.</summary>
    [ObservableProperty]
    private bool _searchDefinitions;

    /// <summary>Whether number columns are searched.</summary>
    [ObservableProperty]
    private bool _includeNumbers;

    /// <summary>Whether date columns are searched.</summary>
    [ObservableProperty]
    private bool _includeDates;

    /// <summary>Whether UUID columns are searched.</summary>
    [ObservableProperty]
    private bool _includeIdentifiers;

    /// <summary>Whether a search is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchObjectsCommand), nameof(PrepareCommand), nameof(SearchDataCommand), nameof(SearchInDataCommand))]
    private bool _isBusy;

    /// <summary>Outcome of the search of objects.</summary>
    [ObservableProperty]
    private string? _objectsStatus;

    /// <summary>Icon of the outcome: <c>Success</c> or <c>Warning</c>; empty while there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasObjectsOutcome))]
    private string? _objectsOutcome;

    /// <summary>Outcome of the search of data.</summary>
    [ObservableProperty]
    private string? _dataStatus;

    /// <summary>Icon of the outcome of the search of data.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDataOutcome))]
    private string? _dataOutcome;

    /// <summary>What the search of data would read, or null before it is asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    private string? _planSummary;

    /// <summary>The warning about production, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProduction))]
    private string? _productionWarning;

    /// <summary>The warning about sampled fields, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSampled))]
    private string? _sampleWarning;

    /// <summary>The schema searched, or "all".</summary>
    [ObservableProperty]
    private string? _selectedSchema;

    /// <summary>The object selected in the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenObjectCommand))]
    private FoundRow? _selectedObject;

    /// <summary>The finding selected in the list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFindingCommand))]
    private FindingRow? _selectedFinding;

    /// <summary>Whether there is an outcome of the objects.</summary>
    public bool HasObjectsOutcome => ObjectsOutcome is not null;

    /// <summary>Whether there is an outcome of the data.</summary>
    public bool HasDataOutcome => DataOutcome is not null;

    /// <summary>Whether the plan of the data search is shown.</summary>
    public bool HasPlan => PlanSummary is not null;

    /// <summary>Whether to warn about production.</summary>
    public bool IsProduction => ProductionWarning is not null;

    /// <summary>Whether to warn about sampled fields.</summary>
    public bool IsSampled => SampleWarning is not null;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Page explanation.</summary>
    public string Intro => Strings.SearchIntro;

    /// <summary>Label.</summary>
    public string ConnectionLabel => Strings.SearchConnection;

    /// <summary>Label.</summary>
    public string TermLabel => Strings.SearchTerm;

    /// <summary>Tab.</summary>
    public string ObjectsTab => Strings.SearchObjectsTab;

    /// <summary>Tab.</summary>
    public string DataTab => Strings.SearchDataTab;

    /// <summary>Button.</summary>
    public string SearchText => Strings.SearchRun;

    /// <summary>Button.</summary>
    public string PrepareText => Strings.SearchPrepare;

    /// <summary>Button.</summary>
    public string StartText => Strings.SearchStart;

    /// <summary>Button.</summary>
    public string OpenText => Strings.SearchOpenItem;

    /// <summary>Check box.</summary>
    public string DefinitionsText => Strings.SearchDefinitions;

    /// <summary>Check box.</summary>
    public string NumbersText => Strings.SearchNumbers;

    /// <summary>Check box.</summary>
    public string DatesText => Strings.SearchDates;

    /// <summary>Check box.</summary>
    public string IdentifiersText => Strings.SearchIdentifiers;

    /// <summary>Label.</summary>
    public string SchemaLabel => Strings.SearchSchema;

    /// <summary>Hint.</summary>
    public string ObjectsHint => Strings.SearchHintObjects;

    /// <summary>Hint.</summary>
    public string DataHint => Strings.SearchHintData;

    /// <summary>What the search of objects does not read.</summary>
    public string NamesOnlyText => Strings.SearchNamesOnly;

    /// <summary>Button.</summary>
    public string SearchInDataText => Strings.SearchInData;

    /// <summary>Heading.</summary>
    public string NotSearchedText => Strings.SearchNotSearched;

    /// <summary>Column header.</summary>
    public string KindHeader => Strings.SearchColumnKind;

    /// <summary>Column header.</summary>
    public string NameHeader => Strings.SearchColumnName;

    /// <summary>Column header.</summary>
    public string WhereHeader => Strings.SearchColumnWhere;

    /// <summary>Column header.</summary>
    public string TableHeader => Strings.SearchColumnTable;

    /// <summary>Column header.</summary>
    public string ColumnHeader => Strings.SearchColumnColumn;

    /// <summary>Column header.</summary>
    public string KeyHeader => Strings.SearchColumnKey;

    /// <summary>Column header.</summary>
    public string SnippetHeader => Strings.SearchColumnSnippet;
#pragma warning restore CA1822

    /// <inheritdoc />
    public override Task OnNavigatedToAsync()
    {
        Connection ??= Connections.FirstOrDefault();
        if (Connection is null)
        {
            ObjectsStatus = DataStatus = Strings.SearchNeedConnection;
            ObjectsOutcome = DataOutcome = "Warning";
        }

        return Task.CompletedTask;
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
        Objects.Clear();
        Findings.Clear();
        ObjectsLeftOut.Clear();
        DataLeftOut.Clear();
        ObjectsStatus = DataStatus = ObjectsOutcome = DataOutcome = null;
        ForgetPlan();
    }

    private void ForgetPlan()
    {
        _plan = null;
        Schemas.Clear();
        PlanSummary = ProductionWarning = SampleWarning = null;
        SearchDataCommand.NotifyCanExecuteChanged();
    }

    private bool CanSearch() => Connection is not null && !IsBusy && Term.Trim().Length > 0;

    private bool CanPrepare() => Connection is not null && !IsBusy;

    private bool CanSearchData() => CanSearch() && _plan is { Tables.Count: > 0 };

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchObjectsAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        var request = new ObjectSearchRequest(
            connection.Session.SessionId.Value, Term, Kinds.Where(k => k.IsSelected).Select(k => k.Kind).ToHashSet(), SearchDefinitions);
        IsBusy = true;
        Objects.Clear();
        ObjectsLeftOut.Clear();
        ObjectsStatus = ObjectsOutcome = null;
        using var run = Operation.Begin(Strings.SearchStageObjects);
        try
        {
            var result = await _useCases.RunAsync<ISearchObjectsUseCase, Result<ObjectSearchDto>>(uc => uc.ExecuteAsync(request, run.Token));
            if (Connection != connection)
            {
                return;
            }

            if (result.IsFailure)
            {
                ObjectsStatus = Failure(result.Error, result.IsCancelled);
                ObjectsOutcome = result.IsCancelled ? "Warning" : "Failure";
                UserNotices.Post(!result.IsCancelled, ObjectsStatus);
                return;
            }

            foreach (var item in result.Value.Objects)
            {
                Objects.Add(new FoundRow(
                    item,
                    KindName(item.Kind),
                    item.Name,
                    string.Join(".", new[] { item.Schema, item.Table }.Where(p => !string.IsNullOrEmpty(p))),
                    item.InDefinition ? Strings.SearchInDefinition : string.Empty));
            }

            foreach (var left in result.Value.NotSearched)
            {
                ObjectsLeftOut.Add(Describe(left, isKind: true));
            }

            (ObjectsOutcome, ObjectsStatus) = Summary(Objects.Count, result.Value.IsComplete, result.Value.Cancelled);
            UserNotices.Post(false, ObjectsStatus, isWarning: ObjectsOutcome == "Warning");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanPrepare))]
    private async Task PrepareAsync()
    {
        if (Connection is not { } connection)
        {
            return;
        }

        ForgetPlan();
        IsBusy = true;
        DataStatus = DataOutcome = null;
        using var run = Operation.Begin(Strings.SearchStagePlan);
        try
        {
            var id = connection.Session.SessionId.Value;
            var result = await _useCases.RunAsync<ISearchDataUseCase, Result<DataSearchPlanDto>>(uc => uc.PlanAsync(id, run.Token));
            if (Connection != connection)
            {
                return;
            }

            if (result.IsFailure)
            {
                DataStatus = Failure(result.Error, result.IsCancelled);
                DataOutcome = result.IsCancelled ? "Warning" : "Failure";
                UserNotices.Post(!result.IsCancelled, DataStatus);
                return;
            }

            _plan = result.Value;
            Schemas.Add(Strings.SearchAllSchemas);
            foreach (var schema in _plan.Tables.Select(t => t.Schema).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal))
            {
                Schemas.Add(schema!);
            }

            SelectedSchema = Schemas[0];
            ProductionWarning = _plan.Environment == EnvironmentKind.Production ? Strings.SearchProduction : null;
            SampleWarning = _plan.SampledFields ? Strings.SearchSampleWarning : null;
            DescribePlan();
        }
        finally
        {
            IsBusy = false;
            SearchDataCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedSchemaChanged(string? value) => DescribePlan();

    private List<SearchTableDto> Chosen() => _plan is null
        ? []
        : [.. _plan.Tables.Where(t => SelectedSchema is null || SelectedSchema == Strings.SearchAllSchemas || t.Schema == SelectedSchema)];

    private void DescribePlan()
    {
        if (_plan is null)
        {
            return;
        }

        var tables = Chosen();
        var known = tables.Where(t => t.EstimatedRows is not null).ToList();
        var text = Strings.Format(Strings.SearchPlan, tables.Count);
        text += " " + (known.Count == 0
            ? Strings.SearchPlanNoEstimate
            : Strings.Format(Strings.SearchPlanRows, known.Sum(t => t.EstimatedRows!.Value).ToString("N0", Strings.Culture ?? CultureInfo.CurrentCulture), known.Count));
        if (_plan.Tables.Count >= DataSearchPlanDto.MaxTables)
        {
            text += " " + Strings.Format(Strings.SearchTableListCut, DataSearchPlanDto.MaxTables);
        }

        PlanSummary = text;
    }

    [RelayCommand(CanExecute = nameof(CanSearchData))]
    private async Task SearchDataAsync()
    {
        if (Connection is not { } connection || _plan is null)
        {
            return;
        }

        var tables = Chosen();
        if (tables.Count == 0)
        {
            return;
        }

        var request = new DataSearchRequest(connection.Session.SessionId.Value, Term, tables, IncludeNumbers, IncludeDates, IncludeIdentifiers);
        var listCut = _plan.Tables.Count >= DataSearchPlanDto.MaxTables;
        IsBusy = true;
        Findings.Clear();
        DataLeftOut.Clear();
        DataStatus = DataOutcome = null;
        using var run = Operation.Begin(Strings.Format(Strings.SearchStageData, tables[0].Display));
        var finished = false;
        try
        {
            // Findings show while the search runs; the result has them all and replaces them at the end.
            var progress = run.Progress(p => (
                Strings.Format(Strings.SearchStageData, p.Stage),
                Strings.Format(Strings.SearchProgress, Math.Min((p.Completed ?? 0) + 1, p.Total ?? 0), p.Total)));
            var found = new Progress<IReadOnlyList<DataFindingDto>>(batch =>
            {
                if (!finished && Connection == connection)
                {
                    foreach (var finding in batch)
                    {
                        Findings.Add(new FindingRow(finding));
                    }
                }
            });
            var result = await _useCases.RunAsync<ISearchDataUseCase, Result<DataSearchDto>>(
                uc => uc.ExecuteAsync(request, progress, found, run.Token));
            finished = true;
            if (Connection != connection)
            {
                return;
            }

            if (result.IsFailure)
            {
                DataStatus = Failure(result.Error, result.IsCancelled);
                DataOutcome = result.IsCancelled ? "Warning" : "Failure";
                UserNotices.Post(!result.IsCancelled, DataStatus);
                return;
            }

            Findings.Clear();
            foreach (var finding in result.Value.Findings)
            {
                Findings.Add(new FindingRow(finding));
            }

            foreach (var left in result.Value.NotSearched)
            {
                DataLeftOut.Add(Describe(left, isKind: false));
            }

            if (listCut)
            {
                DataLeftOut.Add(Strings.Format(Strings.SearchTableListCut, DataSearchPlanDto.MaxTables));
            }

            (DataOutcome, DataStatus) = Summary(Findings.Count, result.Value.IsComplete && !listCut, result.Value.Cancelled);
            UserNotices.Post(false, DataStatus, isWarning: DataOutcome == "Warning");
        }
        finally
        {
            finished = true;
            IsBusy = false;
        }
    }

    /// <summary>Shows the data tab and lists its tables; the search itself is still started by the user.</summary>
    [RelayCommand(CanExecute = nameof(CanPrepare))]
    private async Task SearchInDataAsync()
    {
        SelectedTab = 1;
        if (!HasPlan)
        {
            await PrepareAsync();
        }
    }

    private bool CanOpenObject() => SelectedObject is not null;

    private bool CanOpenFinding() => SelectedFinding is not null;

    /// <summary>Locates the selected object in the explorer.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenObject))]
    private async Task OpenObjectAsync()
    {
        if (SelectedObject is not { } row || Connection is not { } connection || Locate is null || !_workspaces.IsUsable(connection))
        {
            return;
        }

        if (!await Locate(connection, row.Object))
        {
            ObjectsStatus = Strings.SearchNotLocated;
            ObjectsOutcome = "Failure";
            UserNotices.Post(true, ObjectsStatus);
        }
    }

    /// <summary>Opens the table of the selected finding, filtered.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenFinding))]
    private async Task OpenFindingAsync()
    {
        if (SelectedFinding is not { } row || Connection is not { } connection || !_workspaces.IsUsable(connection))
        {
            return;
        }

        var opening = connection.OpenFilteredAsync(row.Finding.Table.ObjectId, row.Finding.Table.Name, row.Finding.Column, row.Finding.Matched);
        _workspaces.Activate(connection);
        await opening;
    }

    private static string KindName(FoundObjectKind kind) => kind switch
    {
        FoundObjectKind.Table => Strings.SearchKindTable,
        FoundObjectKind.Column => Strings.SearchKindColumn,
        FoundObjectKind.View => Strings.SearchKindView,
        FoundObjectKind.Routine => Strings.SearchKindRoutine,
        FoundObjectKind.Index => Strings.SearchKindIndex,
        _ => Strings.SearchKindTrigger,
    };

    private static string Failure(Error error, bool cancelled) =>
        cancelled ? Strings.SearchCancelled
        : error.Code == "search.unsupported" ? Strings.SearchUnsupported
        : error.Code == "search.term_invalid" ? Strings.SearchNeedTerm
        : ErrorTexts.Describe(error.Code, error.Message);

    // Nothing found is information; anything left out makes the result partial.
    private static (string Outcome, string Status) Summary(int count, bool complete, bool cancelled)
    {
        var found = count == 0 ? Strings.SearchNothing : Strings.Format(Strings.SearchFound, count);
        var state = cancelled ? Strings.SearchCancelled : complete ? Strings.SearchComplete : Strings.SearchPartial;
        return (complete ? "Success" : "Warning", state + " " + found);
    }

    private static string Describe(NotSearchedDto left, bool isKind)
    {
        var name = isKind && Enum.TryParse<FoundObjectKind>(left.Name, out var kind) ? KindName(kind) : left.Name;
        var reason = left.Reason switch
        {
            NotSearchedReason.Timeout => Strings.SearchReasonTimeout,
            NotSearchedReason.TotalLimit => Strings.SearchReasonTotalLimit,
            NotSearchedReason.Cut => Strings.SearchReasonCut,
            NotSearchedReason.TooManyColumns => Strings.SearchReasonTooManyColumns,
            NotSearchedReason.Cancelled => Strings.SearchReasonCancelled,
            _ => Strings.SearchReasonFailed,
        };
        return name + ": " + reason + (string.IsNullOrEmpty(left.Detail) ? string.Empty : ". " + left.Detail);
    }
}
