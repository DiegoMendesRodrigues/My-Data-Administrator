using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Connectors;
using MyDataAdministrator.Application.Contracts.Browsing;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>How one column shows and filters.</summary>
public sealed partial class ColumnSettingViewModel : ViewModelBase
{
    internal ColumnSettingViewModel(int index, string name, IReadOnlyList<ChoiceItem> orders, IReadOnlyList<ChoiceItem> operators)
    {
        Index = index;
        Name = name;
        Orders = orders;
        Operators = operators;
        _order = orders[0];
        _operator = operators[0];
    }

    /// <summary>Position in the result, from zero.</summary>
    public int Index { get; }

    /// <summary>Position shown to the user.</summary>
    public int Number => Index + 1;

    /// <summary>Column name.</summary>
    public string Name { get; }

    /// <summary>Choices of order.</summary>
    public IReadOnlyList<ChoiceItem> Orders { get; }

    /// <summary>Choices of criterion.</summary>
    public IReadOnlyList<ChoiceItem> Operators { get; }

    /// <summary>Whether the column shows.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    /// <summary>Whether the column stays on the left when scrolling.</summary>
    [ObservableProperty]
    private bool _isPinned;

    /// <summary>Order chosen.</summary>
    [ObservableProperty]
    private ChoiceItem _order;

    /// <summary>Criterion chosen.</summary>
    [ObservableProperty]
    private ChoiceItem _operator;

    /// <summary>Value of the criterion.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>Whether the search box of the window keeps the row.</summary>
    [ObservableProperty]
    private bool _matches = true;

    internal ColumnSettingViewModel Copy() => new(Index, Name, Orders, Operators)
    {
        IsVisible = IsVisible,
        IsPinned = IsPinned,
        Order = Order,
        Operator = Operator,
        Value = Value,
    };
}

/// <summary>The window "customize filters": a copy of the settings, applied only on "Apply".</summary>
public sealed partial class ResultFilterViewModel : ViewModelBase
{
    private readonly ResultGridViewModel _grid;

    internal ResultFilterViewModel(ResultGridViewModel grid, IEnumerable<ColumnSettingViewModel> columns)
    {
        _grid = grid;
        Columns = [.. columns.Select(c => c.Copy())];
    }

    /// <summary>The columns.</summary>
    public ObservableCollection<ColumnSettingViewModel> Columns { get; }

    /// <summary>Text that narrows the list by name.</summary>
    [ObservableProperty]
    private string _search = string.Empty;

    /// <summary>Where the filter works: on the server for an opened table, on the loaded rows for a query result.</summary>
    public string Scope => _grid.Browser is null ? Strings.FilterScopeLoaded : Strings.FilterScopeServer;

    partial void OnSearchChanged(string value)
    {
        foreach (var column in Columns)
        {
            column.Matches = column.Name.Contains(value, StringComparison.CurrentCultureIgnoreCase);
        }
    }

    /// <summary>Applies what was chosen.</summary>
    [RelayCommand]
    private Task ApplyAsync() => _grid.ApplySettingsAsync(Columns);
}

public sealed partial class ResultGridViewModel
{
    private IReadOnlyList<ResultRowViewModel> _allRows = [];
    private List<ColumnSettingViewModel> _settings = [];

    /// <summary>Visibility and pinning of the columns, for the view.</summary>
    public IReadOnlyList<ColumnSettingViewModel> ColumnSettings => _settings;

    /// <summary>Raised when the columns must be shown, hidden or pinned again.</summary>
    public event EventHandler? ColumnLayoutChanged;

    /// <summary>Whether a filter or an order chosen by the user is in force.</summary>
    public bool HasFilters => _settings.Any(s => s.Order.Value.Length > 0 || s.Operator.Value.Length > 0);

    /// <summary>A copy of the settings for the filter window.</summary>
    public ResultFilterViewModel CreateFilter() => new(this, _settings);

    private void ResetSettings(IReadOnlyList<string> names)
    {
        ChoiceItem[] orders = [new(string.Empty, "—"), new("asc", Strings.FilterOrderAscending), new("desc", Strings.FilterOrderDescending)];
        ChoiceItem[] operators =
        [
            new(string.Empty, "—"),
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
        _settings = [.. names.Select((n, i) => new ColumnSettingViewModel(i, n, orders, operators))];
        OnPropertyChanged(nameof(HasFilters));
    }

    internal async Task ApplySettingsAsync(IEnumerable<ColumnSettingViewModel> chosen)
    {
        if (HasPendingChanges)
        {
            return;
        }

        _settings = [.. chosen.Select(c => c.Copy())];
        OnPropertyChanged(nameof(HasFilters));
        ColumnLayoutChanged?.Invoke(this, EventArgs.Empty);
        if (Browser is { } browser)
        {
            var filters = _settings.Where(s => s.Operator.Value.Length > 0)
                .Select(s => new BrowseFilterDto(s.Name, Enum.Parse<BrowseOperator>(s.Operator.Value), NeedsValue(s) ? s.Value : null))
                .ToList();
            var sort = _settings.Where(s => s.Order.Value.Length > 0).Select(s => new BrowseSort(s.Name, s.Order.Value == "desc")).ToList();
            await browser.ApplyCriteriaAsync(filters, sort);
        }
        else
        {
            FilterLoadedRows();
        }
    }

    [RelayCommand]
    private Task RemoveFiltersAsync()
    {
        var clean = _settings.Select(s =>
        {
            var copy = s.Copy();
            copy.Order = copy.Orders[0];
            copy.Operator = copy.Operators[0];
            copy.Value = string.Empty;
            return copy;
        });
        return ApplySettingsAsync(clean.ToList());
    }

    private static bool NeedsValue(ColumnSettingViewModel setting) =>
        setting.Operator.Value is not (nameof(BrowseOperator.IsNull) or nameof(BrowseOperator.IsNotNull));

    // A query result is filtered where it is: only the rows already read, and nothing is sent to the database.
    private void FilterLoadedRows()
    {
        IEnumerable<ResultRowViewModel> rows = _allRows;
        foreach (var setting in _settings.Where(s => s.Operator.Value.Length > 0))
        {
            var criterion = new LoadedCriterion(setting);
            rows = rows.Where(criterion.Matches);
        }

        IOrderedEnumerable<ResultRowViewModel>? ordered = null;
        foreach (var setting in _settings.Where(s => s.Order.Value.Length > 0))
        {
            var index = setting.Index;
            object? Key(ResultRowViewModel row) => row.Raw?[index];
            var comparer = Comparer<object?>.Create(Compare);
            ordered = (ordered, setting.Order.Value) switch
            {
                (null, "desc") => rows.OrderByDescending(Key, comparer),
                (null, _) => rows.OrderBy(Key, comparer),
                (_, "desc") => ordered!.ThenByDescending(Key, comparer),
                _ => ordered!.ThenBy(Key, comparer),
            };
        }

        SelectedRow = null;
        Rows = [.. ordered ?? rows];
        OnPropertyChanged(nameof(PlainText));
        OnPropertyChanged(nameof(RecordFields));
    }

    private static int Compare(object? left, object? right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => -1,
        (_, null) => 1,
        _ when left.GetType() == right.GetType() && left is IComparable comparable => comparable.CompareTo(right),
        _ => string.Compare(Format(left), Format(right), StringComparison.CurrentCultureIgnoreCase),
    };

    // What was typed is read once, not once per row.
    private sealed class LoadedCriterion(ColumnSettingViewModel setting)
    {
        private readonly BrowseOperator _operation = Enum.Parse<BrowseOperator>(setting.Operator.Value);
        private readonly int _index = setting.Index;
        private readonly string _typed = setting.Value;
        private readonly decimal? _number = decimal.TryParse(setting.Value, NumberStyles.Number, CultureInfo.CurrentCulture, out var number) ? number : null;
        private readonly DateTime? _date = DateTime.TryParse(setting.Value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var date) ? date : null;

        public bool Matches(ResultRowViewModel row)
        {
            var value = row.Raw?[_index];
            if (_operation is BrowseOperator.IsNull or BrowseOperator.IsNotNull)
            {
                return value is null == (_operation == BrowseOperator.IsNull);
            }

            if (value is null)
            {
                return false;
            }

            var text = row.Cells[_index];
            return _operation switch
            {
                BrowseOperator.Equals => Order(value, text) == 0,
                BrowseOperator.NotEquals => Order(value, text) != 0,
                BrowseOperator.Contains => text.Contains(_typed, StringComparison.CurrentCultureIgnoreCase),
                BrowseOperator.StartsWith => text.StartsWith(_typed, StringComparison.CurrentCultureIgnoreCase),
                BrowseOperator.Less => Order(value, text) < 0,
                BrowseOperator.LessOrEqual => Order(value, text) <= 0,
                BrowseOperator.Greater => Order(value, text) > 0,
                _ => Order(value, text) >= 0,
            };
        }

        private int Order(object value, string text) => value switch
        {
            // A double has 15 digits: two long identifiers next to each other would be "equal".
            float or double when _number is { } number => Convert.ToDouble(value, CultureInfo.InvariantCulture).CompareTo((double)number),
            IConvertible and not (string or bool or DateTime or char) when _number is { } number =>
                Convert.ToDecimal(value, CultureInfo.InvariantCulture).CompareTo(number),
            DateTime date when _date is { } when => date.CompareTo(when),
            _ => string.Compare(text, _typed, StringComparison.CurrentCultureIgnoreCase),
        };
    }
}
