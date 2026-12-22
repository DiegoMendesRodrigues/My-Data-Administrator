using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Abstractions.UseCases;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Application.Contracts.Export;
using MyDataAdministrator.BuildingBlocks;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

using MyDataAdministrator.Presentation.ViewModels.Services;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>
/// Paging, sorting and filtering of an opened table or view (RF-MDA-030). Everything is done by the server:
/// the grid only ever holds one page. With a primary key the pages follow it (no offset); otherwise they
/// use the offset and, without any order, the user is told that the order is up to the server.
/// </summary>
public sealed partial class TableBrowserViewModel : ViewModelBase
{
    /// <summary>Rows of a page until the user chooses another number.</summary>
    internal const int DefaultResultSize = 200;

    private const int MaxResultSize = 1000;

    private readonly SessionWorkspaceViewModel _owner;
    private readonly string _objectId;

    /// <summary>Object ID of the table or view shown.</summary>
    internal string ObjectId => _objectId;
    private readonly bool _isTable;
    private readonly List<IReadOnlyList<object?>?> _keys = [null];
    private IReadOnlyList<BrowseColumnDto>? _columns;
    private IReadOnlyList<BrowseSort> _sort = [];
    private IReadOnlyList<BrowseFilterDto> _filters = [];
    private int _pageIndex;
    private bool _usesKeyset;
    private IReadOnlyList<object?>? _nextKey;
    private bool _hasMore;
    private int _resultSize = DefaultResultSize;
    private readonly bool _attached;
    private readonly Func<Task>? _reload;
    private readonly HashSet<int> _unmapped = [];
    private readonly IReadOnlyList<int> _keyOrder = [];

    /// <summary>
    /// The editing of the rows of a query result that reads one table (ADR-MDA-057): the columns are those of the result, matched by
    /// name to those of the table. A result column with no match, or with a repeated name, stays read-only.
    /// </summary>
    internal TableBrowserViewModel(
        SessionWorkspaceViewModel owner, string objectId, string name, ResultGridViewModel grid,
        IReadOnlyList<BrowseColumnDto> tableColumns, Func<Task> reload)
        : this(owner, objectId, name, isTable: true, grid)
    {
        _attached = true;
        _reload = reload;
        var names = grid.Columns;
        var mapped = new BrowseColumnDto[names.Count];
        var keys = new SortedList<int, int>();
        var keyCount = tableColumns.Count(c => c.IsPrimaryKey);
        for (var i = 0; i < names.Count; i++)
        {
            var matches = Enumerable.Range(0, tableColumns.Count)
                .Where(t => string.Equals(tableColumns[t].Name, names[i], StringComparison.OrdinalIgnoreCase)).ToList();
            var unique = names.Count(n => string.Equals(n, names[i], StringComparison.OrdinalIgnoreCase)) == 1;
            if (matches.Count == 1 && unique)
            {
                mapped[i] = tableColumns[matches[0]];
                if (mapped[i].IsPrimaryKey)
                {
                    keys.Add(matches[0], i);
                }
            }
            else
            {
                mapped[i] = new BrowseColumnDto(names[i], null, false, BrowseValueKind.Other);
                _unmapped.Add(i);
            }
        }

        _columns = mapped;
        _keyOrder = keys.Count == keyCount ? [.. keys.Values] : [];
        UpdateEditability();
    }

    internal TableBrowserViewModel(SessionWorkspaceViewModel owner, string objectId, string name, bool isTable = false)
        : this(owner, objectId, name, isTable, null)
    {
    }

    private TableBrowserViewModel(SessionWorkspaceViewModel owner, string objectId, string name, bool isTable, ResultGridViewModel? grid)
    {
        _isTable = isTable;
        _owner = owner;
        _objectId = objectId;
        Name = name;
        if (grid is null)
        {
            Grid = new ResultGridViewModel(name, this) { CloseTab = CloseCommand };
            Grid.Export = new ExportViewModel(owner, name, CreateExportRequest);
        }
        else
        {
            Grid = grid;
        }

        Import = new ImportViewModel(owner, objectId, () => LoadAsync());
        Operators =
        [
            new(nameof(BrowseOperator.Equals), Strings.BrowseOpEquals),
            new(nameof(BrowseOperator.NotEquals), Strings.BrowseOpNotEquals),
            new(nameof(BrowseOperator.Contains), Strings.BrowseOpContains),
            new(nameof(BrowseOperator.StartsWith), Strings.BrowseOpStartsWith),
            new(nameof(BrowseOperator.Less), Strings.BrowseOpLess),
            new(nameof(BrowseOperator.LessOrEqual), Strings.BrowseOpLessOrEqual),
            new(nameof(BrowseOperator.Greater), Strings.BrowseOpGreater),
            new(nameof(BrowseOperator.GreaterOrEqual), Strings.BrowseOpGreaterOrEqual),
            new(nameof(BrowseOperator.IsNull), Strings.BrowseOpIsNull),
            new(nameof(BrowseOperator.IsNotNull), Strings.BrowseOpIsNotNull),
        ];
        _selectedOperator = Operators[0];
    }

    /// <summary>Table or view name.</summary>
    public string Name { get; }

    /// <summary>The grid this browser feeds.</summary>
    public ResultGridViewModel Grid { get; }

    /// <summary>Columns the user can filter by.</summary>
    public ObservableCollection<ChoiceItem> FilterColumns { get; } = [];

    /// <summary>Filter operators.</summary>
    public IReadOnlyList<ChoiceItem> Operators { get; }

    /// <summary>Column of the filter.</summary>
    [ObservableProperty]
    private ChoiceItem? _selectedFilterColumn;

    /// <summary>Operator of the filter.</summary>
    [ObservableProperty]
    private ChoiceItem _selectedOperator;

    /// <summary>Text of the filter value.</summary>
    [ObservableProperty]
    private string _filterValue = string.Empty;

    /// <summary>Message about the page or the last failure.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    /// <summary>Whether <see cref="Status"/> is a failure.</summary>
    [ObservableProperty]
    private bool _statusIsError;

    /// <summary>Whether a page is being read.</summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>Warning when the object has no primary key and no sort.</summary>
    [ObservableProperty]
    private string? _orderWarning;

    /// <summary>Text of the page counter.</summary>
    [ObservableProperty]
    private string _pageText = string.Empty;

    /// <summary>Whether <see cref="Status"/> has text.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(Status);

    /// <summary>Whether <see cref="OrderWarning"/> has text.</summary>
    public bool HasOrderWarning => !string.IsNullOrEmpty(OrderWarning);

    /// <summary>Whether the filter value box is needed.</summary>
    public bool NeedsValue => SelectedOperator.Value is not (nameof(BrowseOperator.IsNull) or nameof(BrowseOperator.IsNotNull));

    /// <summary>Label.</summary>
    public string FilterColumnLabel => Strings.BrowseFilterColumn;

    /// <summary>Label.</summary>
    public string FilterValueLabel => Strings.BrowseFilterValue;

    /// <summary>Label.</summary>
    public string ApplyText => Strings.BrowseApply;

    /// <summary>Label.</summary>
    public string ClearText => Strings.BrowseClear;

    /// <summary>Label.</summary>
    public string PreviousText => Strings.BrowsePrevious;

    /// <summary>Label.</summary>
    public string NextText => Strings.BrowseNext;

    /// <summary>Label.</summary>
    public string CloseText => Strings.BrowseClose;

    /// <summary>Label.</summary>
    public string ReloadText => Strings.BrowseReload;

    /// <summary>The export of the whole table with the filter and the sort on screen.</summary>
    private ExportRequest CreateExportRequest() =>
        new(_owner.Session.SessionId.Value, _objectId, _columns, _sort, _filters, null, ExportFormat.Csv, new ExportOptions(), string.Empty, true);

    /// <summary>Reads the first page.</summary>
    internal Task OpenAsync() => LoadAsync();

    /// <summary>Sorts by <paramref name="column"/>: ascending, then descending, then back to the default order.</summary>
    [RelayCommand]
    private Task SortAsync(string column)
    {
        if (HasPending)
        {
            return RefuseWhilePendingAsync();
        }

        var current = _sort.FirstOrDefault(s => s.Column == column);
        _sort = current switch
        {
            null => [new BrowseSort(column, false)],
            { Descending: false } => [new BrowseSort(column, true)],
            _ => [],
        };
        return ResetAndLoadAsync();
    }

    [RelayCommand]
    private Task ApplyAsync()
    {
        if (HasPending)
        {
            return RefuseWhilePendingAsync();
        }

        _filters = SelectedFilterColumn is null
            ? []
            : [new BrowseFilterDto(SelectedFilterColumn.Value, Enum.Parse<BrowseOperator>(SelectedOperator.Value), NeedsValue ? FilterValue : null)];
        return ResetAndLoadAsync();
    }

    [RelayCommand]
    private Task ClearAsync()
    {
        if (HasPending)
        {
            return RefuseWhilePendingAsync();
        }

        FilterValue = string.Empty;
        _filters = [];
        return ResetAndLoadAsync();
    }

    [RelayCommand]
    private Task ReloadAsync() => HasPending ? RefuseWhilePendingAsync() : LoadAsync();

    private bool CanGoNext() => _hasMore && !IsLoading && !HasPending;

    private bool CanGoPrevious() => _pageIndex > 0 && !IsLoading && !HasPending;

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private Task NextAsync()
    {
        _pageIndex++;
        if (_usesKeyset)
        {
            _keys.Add(_nextKey);
        }

        return LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private Task PreviousAsync()
    {
        _pageIndex--;
        if (_usesKeyset && _keys.Count > 1)
        {
            _keys.RemoveAt(_keys.Count - 1);
        }

        return LoadAsync();
    }

    /// <summary>Rows of each page; changing it goes back to the first page.</summary>
    internal int ResultSize => _resultSize;

    /// <summary>Whether there is a page after the one shown.</summary>
    internal bool HasNextPage => !_attached && _hasMore;

    /// <summary>Whether there is a page before the one shown.</summary>
    internal bool HasPreviousPage => !_attached && _pageIndex > 0;

    internal Task SetResultSizeAsync(int value)
    {
        if (HasPending)
        {
            return RefuseWhilePendingAsync();
        }

        _resultSize = Math.Clamp(value, 1, MaxResultSize);
        return ResetAndLoadAsync();
    }

    internal Task FirstPageAsync() => HasPending ? RefuseWhilePendingAsync() : ResetAndLoadAsync();

    /// <summary>Applies the filters and the order chosen in the filter window.</summary>
    internal Task ApplyCriteriaAsync(IReadOnlyList<BrowseFilterDto> filters, IReadOnlyList<BrowseSort> sort)
    {
        if (HasPending)
        {
            return RefuseWhilePendingAsync();
        }

        _filters = filters;
        _sort = sort;
        return ResetAndLoadAsync();
    }

    private Task ReloadDataAsync() => _reload is null ? LoadAsync() : _reload();

    /// <summary>Removes the grid from the tab it was opened in.</summary>
    [RelayCommand]
    private void Close()
    {
        if (HasPending)
        {
            _ = RefuseWhilePendingAsync();
            return;
        }

        _owner.CloseBrowser(this);
    }

    /// <summary>Whether the last read failed and there is nothing to show.</summary>
    public bool LoadFailed { get; private set; }

    private void SetLoadFailed(bool value)
    {
        LoadFailed = value;
        Grid.RaiseLoadState();
    }

    partial void OnSelectedOperatorChanged(ChoiceItem value) => OnPropertyChanged(nameof(NeedsValue));

    partial void OnOrderWarningChanged(string? value) => OnPropertyChanged(nameof(HasOrderWarning));

    partial void OnIsLoadingChanged(bool value)
    {
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
    }

    private Task ResetAndLoadAsync()
    {
        _pageIndex = 0;
        _keys.Clear();
        _keys.Add(null);
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        Status = null;
        StatusIsError = false;
        SetLoadFailed(false);
        try
        {
            var request = new BrowseTableRequest(
                _owner.Session.SessionId.Value, _objectId, _columns, _sort, _filters, _resultSize,
                _usesKeyset ? _keys[^1] : null, _usesKeyset ? 0 : _pageIndex * _resultSize);
            var result = await _owner.RunAsync<IBrowseTableDataUseCase, Result<DataPageDto>>(
                uc => uc.ExecuteAsync(request, CancellationToken.None));

            if (result.IsFailure)
            {
                Status = result.IsCancelled ? Strings.BrowseCancelled : Strings.Format(Strings.BrowseFailed, ErrorTexts.Describe(result.Error.Code, result.Error.Message));
                UserNotices.Post(!result.IsCancelled, Status);
                StatusIsError = !result.IsCancelled;
                // With nothing read yet there is nothing to filter, page or export.
                SetLoadFailed(!result.IsCancelled && Grid.Rows.Count == 0);
                if (_pageIndex > 0)
                {
                    // Stay where we were: the page that failed was never shown.
                    _pageIndex--;
                    if (_usesKeyset && _keys.Count > 1)
                    {
                        _keys.RemoveAt(_keys.Count - 1);
                    }
                }

                return;
            }

            var page = result.Value;
            if (_columns is null)
            {
                _columns = page.Columns;
                foreach (var column in page.Columns)
                {
                    FilterColumns.Add(new ChoiceItem(column.Name, column.Name));
                }

                SelectedFilterColumn ??= FilterColumns.FirstOrDefault();
            }

            // The key and the mode come with the page, so that a later request repeats them.
            _usesKeyset = page.UsesKeyset;
            if (_usesKeyset && _keys.Count == 0)
            {
                _keys.Add(null);
            }

            _nextKey = page.NextKey;
            _hasMore = page.Page.HasMoreRows;
            UpdateEditability();
            Grid.Show(page.Page);
            OrderWarning = page.IsOrderDeterministic ? null : Strings.BrowseNoOrder;
            PageText = Strings.Format(Strings.BrowsePage, _pageIndex + 1);
            Status = Strings.Format(Strings.BrowseRows, page.Page.Rows.Count);
        }
        finally
        {
            IsLoading = false;
            NextCommand.NotifyCanExecuteChanged();
            PreviousCommand.NotifyCanExecuteChanged();
        }
    }
}
