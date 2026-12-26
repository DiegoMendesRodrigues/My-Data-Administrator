using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Aggregation;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>One calculation the user can ask for.</summary>
public sealed partial class AggregateOptionViewModel(AggregateFunction function, string label) : ViewModelBase
{
    /// <summary>The calculation.</summary>
    public AggregateFunction Function { get; } = function;

    /// <summary>Its name.</summary>
    public string Label { get; } = label;

    /// <summary>Whether it is wanted.</summary>
    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// The window "group and calculate" of a result grid (RF-MDA-037, ADR-MDA-075). The scope is always written: the loaded or
/// selected rows, the whole table or the whole query. The result opens as another result tab.
/// </summary>
public sealed partial class AnalysisViewModel : ViewModelBase
{
    private const string Loaded = "loaded";
    private const string Selected = "selected";
    private const string Table = "table";
    private const string Query = "query";

    private readonly SessionWorkspaceViewModel _owner;
    private readonly ResultGridViewModel _grid;
    private readonly string? _sql;
    private readonly Action<ResultGridViewModel> _open;

    internal AnalysisViewModel(SessionWorkspaceViewModel owner, ResultGridViewModel grid, string? sql, Action<ResultGridViewModel> open)
    {
        _owner = owner;
        _grid = grid;
        _sql = sql;
        _open = open;
        Functions =
        [
            .. Enum.GetValues<AggregateFunction>().Select(f => new AggregateOptionViewModel(f, FunctionName(f))),
        ];
        Functions[0].IsSelected = true;
    }

    /// <summary>What can be calculated over.</summary>
    public ObservableCollection<ChoiceItem> Scopes { get; } = [];

    /// <summary>Columns of the result, with a first empty choice.</summary>
    public ObservableCollection<ChoiceItem> GroupColumns { get; } = [];

    /// <summary>Columns that can be calculated.</summary>
    public ObservableCollection<ChoiceItem> ValueColumns { get; } = [];

    /// <summary>Calculations.</summary>
    public IReadOnlyList<AggregateOptionViewModel> Functions { get; }

    /// <summary>Progress of the calculation.</summary>
    public OperationViewModel Operation { get; } = new();

    /// <summary>Scope chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeNote))]
    private ChoiceItem? _scope;

    /// <summary>First grouping column.</summary>
    [ObservableProperty]
    private ChoiceItem? _group1;

    /// <summary>Second grouping column.</summary>
    [ObservableProperty]
    private ChoiceItem? _group2;

    /// <summary>Third grouping column.</summary>
    [ObservableProperty]
    private ChoiceItem? _group3;

    /// <summary>Column calculated.</summary>
    [ObservableProperty]
    private ChoiceItem? _valueColumn;

    /// <summary>Outcome of the last run.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>What the chosen scope means.</summary>
    public string ScopeNote => Scope?.Value switch
    {
        Table => Strings.AnalysisNoteServer,
        Query => Strings.AnalysisNoteQuery,
        _ => Strings.AnalysisNoteLoaded,
    };

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Window title.</summary>
    public string Title => Strings.AnalysisTitle;

    /// <summary>Label of the scope.</summary>
    public string ScopeText => Strings.AnalysisScope;

    /// <summary>Label of the first grouping.</summary>
    public string Group1Text => Strings.Format(Strings.AnalysisGroupLabel, 1);

    /// <summary>Label of the second grouping.</summary>
    public string Group2Text => Strings.Format(Strings.AnalysisGroupLabel, 2);

    /// <summary>Label of the third grouping.</summary>
    public string Group3Text => Strings.Format(Strings.AnalysisGroupLabel, 3);

    /// <summary>Label of the calculated column.</summary>
    public string ColumnText => Strings.AnalysisColumn;

    /// <summary>Label of the calculations.</summary>
    public string FunctionsText => Strings.AnalysisFunctions;

    /// <summary>Run button.</summary>
    public string RunText => Strings.AnalysisRun;

    /// <summary>Close button.</summary>
    public string CloseText => Strings.GridCancel;
#pragma warning restore CA1822

    /// <summary>Reads the columns, the selection and what the connection can do, before the window shows.</summary>
    public async Task PrepareAsync()
    {
        Status = null;
        StatusIsError = false;
        var previous = Scope?.Value;
        var chosen = new[] { Group1?.Label, Group2?.Label, Group3?.Label, ValueColumn?.Label };
        var serverSide = await _owner.RunAsync<IAggregateDataUseCase, bool>(u => u.CanReadAllAsync(_owner.Session.SessionId.Value));

        Scopes.Clear();
        Scopes.Add(new ChoiceItem(Loaded, Strings.Format(Strings.AnalysisScopeLoaded, _grid.Rows.Count)));
        if (_grid.SelectedRows.Count > 1)
        {
            Scopes.Add(new ChoiceItem(Selected, Strings.Format(Strings.AnalysisScopeSelected, _grid.SelectedRows.Count)));
        }

        if (serverSide && _grid.Browser is not null)
        {
            Scopes.Add(new ChoiceItem(Table, Strings.AnalysisScopeTable));
        }
        else if (serverSide && _sql is not null)
        {
            Scopes.Add(new ChoiceItem(Query, Strings.AnalysisScopeQuery));
        }

        // Selecting rows before opening the window says what the calculation is about.
        Scope = Scopes.FirstOrDefault(s => s.Value == previous)
            ?? Scopes.FirstOrDefault(s => s.Value == Selected) ?? Scopes[0];

        GroupColumns.Clear();
        ValueColumns.Clear();
        GroupColumns.Add(new ChoiceItem(string.Empty, "—"));
        foreach (var name in _grid.Columns)
        {
            GroupColumns.Add(new ChoiceItem(name, name));
            ValueColumns.Add(new ChoiceItem(name, name));
        }

        ChoiceItem Group(string? label) => GroupColumns.FirstOrDefault(c => c.Label == label) ?? GroupColumns[0];
        Group1 = Group(chosen[0]);
        Group2 = Group(chosen[1]);
        Group3 = Group(chosen[2]);
        var current = _grid.CurrentColumn >= 0 && _grid.CurrentColumn < ValueColumns.Count ? _grid.CurrentColumn : 0;
        ValueColumn = ValueColumns.FirstOrDefault(c => c.Label == chosen[3]) ?? ValueColumns.ElementAtOrDefault(current);
    }

    /// <summary>Calculates; true when the result opened.</summary>
    public async Task<bool> RunAsync()
    {
        if (Scope is not { } scope)
        {
            return false;
        }

        var groups = new[] { Group1, Group2, Group3 }.Select(g => g?.Value).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).Distinct().ToList();
        var measures = ValueColumn is { } value
            ? Functions.Where(f => f.IsSelected).Select(f => new AggregateMeasure(value.Value, f.Function)).ToList()
            : [];
        if (groups.Count == 0 && measures.Count == 0)
        {
            StatusIsError = true;
            Status = Strings.AnalysisNothingChosen;
            return false;
        }

        var spec = new AggregateSpec(groups, measures);
        Status = null;
        StatusIsError = false;
        using var run = Operation.Begin(Strings.AnalysisRunning);
        var result = await CalculateAsync(scope.Value, spec, run);
        if (result.IsFailure)
        {
            StatusIsError = !result.IsCancelled;
            Status = result.IsCancelled
                ? Strings.AnalysisCancelled
                : Strings.Format(Strings.AnalysisFailed, ErrorTexts.Describe(result.Error.Code, result.Error.Message));
            UserNotices.Post(!result.IsCancelled, Status);
            return false;
        }

        Open(scope, result.Value);
        return true;
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task CalculateNowAsync() => RunAsync();

    private Task<Result<AggregateResult>> CalculateAsync(string scope, AggregateSpec spec, OperationViewModel.Run run)
    {
        var session = _owner.Session.SessionId.Value;
        var token = run.Token;
        if (scope == Table && _grid.Browser is { } browser)
        {
            var request = new TableAggregateRequest(session, browser.ObjectId, browser.Filters, spec);
            return _owner.RunAsync<IAggregateDataUseCase, Result<AggregateResult>>(u => u.AggregateTableAsync(request, token));
        }

        if (scope == Query && _sql is { } sql)
        {
            var progress = run.Progress(p => (Strings.AnalysisRunning, Strings.Format(Strings.AnalysisReading, p.Completed)));
            var request = new QueryAggregateRequest(session, sql, spec);
            return _owner.RunAsync<IAggregateDataUseCase, Result<AggregateResult>>(u => u.AggregateQueryAsync(request, progress, token));
        }

        var rows = (scope == Selected ? _grid.SelectedRows : _grid.Rows).Where(r => r.Raw is not null).Select(r => r.Raw!).ToList();
        var loaded = new RowsAggregateRequest([.. _grid.Columns], rows, spec);
        return _owner.RunAsync<IAggregateDataUseCase, Result<AggregateResult>>(u => u.AggregateRowsAsync(loaded, token));
    }

    private void Open(ChoiceItem scope, AggregateResult result)
    {
        var columns = result.Columns.Select((c, i) => new QueryColumnDto(
            c.Role switch
            {
                AggregateColumnRole.Group => c.Column,
                AggregateColumnRole.Rows => Strings.AggRows,
                _ => Strings.Format(Strings.AggColumnTitle, FunctionName(c.Function!.Value), c.Column),
            },
            result.Rows.Select(r => r[i]).FirstOrDefault(v => v is not null) is string or null ? "TEXT"
                : result.Rows.Select(r => r[i]).First(v => v is not null) is DateTime or DateTimeOffset or DateOnly or TimeSpan ? "TIMESTAMP" : "NUMERIC",
            null)).ToList();
        var page = new QueryResultPageDto(columns, result.Rows, null, false);

        List<string> notes = [Strings.AnalysisScope + ": " + (scope.Value == Query ? Strings.AnalysisScopeQuery : scope.Label) + "."];
        if (result.Truncated)
        {
            notes.Add(Strings.Format(Strings.AnalysisTruncated, AggregateLimits.MaxGroups.ToString("N0", CultureInfo.CurrentCulture)));
        }

        if (result.Approximate)
        {
            notes.Add(Strings.AnalysisApproximate);
        }

        if (result.DistinctSkipped)
        {
            notes.Add(Strings.AnalysisDistinctSkipped);
        }

        var title = Strings.Format(Strings.AnalysisTabTitle, _owner.ActiveTab.NextCalculationNumber);
        _open(new ResultGridViewModel(0, page, title) { ScopeNote = string.Join(" ", notes), Statement = title });
        Status = Strings.Format(Strings.AnalysisDone, result.Rows.Count);
    }

    private static string FunctionName(AggregateFunction function) => function switch
    {
        AggregateFunction.Count => Strings.AggCount,
        AggregateFunction.Distinct => Strings.AggDistinct,
        AggregateFunction.Nulls => Strings.AggNulls,
        AggregateFunction.Sum => Strings.AggSum,
        AggregateFunction.Average => Strings.AggAverage,
        AggregateFunction.Min => Strings.AggMin,
        _ => Strings.AggMax,
    };
}
