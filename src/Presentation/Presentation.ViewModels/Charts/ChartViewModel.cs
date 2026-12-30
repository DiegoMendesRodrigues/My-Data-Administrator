using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Pages;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.ViewModels.Charts;

/// <summary>A column that can be a series.</summary>
public sealed partial class ChartColumnViewModel(int index, string name) : ViewModelBase
{
    /// <summary>Position in the result.</summary>
    public int Index { get; } = index;

    /// <summary>Column name.</summary>
    public string Name { get; } = name;

    /// <summary>Whether it is drawn.</summary>
    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>A row of the table that says in words what the chart draws.</summary>
/// <param name="Category">X value.</param>
/// <param name="Series">Series number and name, as the legend of the chart shows.</param>
/// <param name="Value">Value, with the share for a pie.</param>
public sealed record ChartRowViewModel(string Category, string Series, string Value);

/// <summary>The chart view of a result grid (RF-MDA-037, ADR-MDA-075): it draws the rows the grid holds.</summary>
public sealed partial class ChartViewModel : ViewModelBase
{
    private readonly ResultGridViewModel _grid;
    private IReadOnlyList<string> _columnNames = [];
    private bool _loading;

    internal ChartViewModel(ResultGridViewModel grid)
    {
        _grid = grid;
        Kinds =
        [
            new(nameof(ChartKind.Bar), Strings.ChartBar),
            new(nameof(ChartKind.Line), Strings.ChartLine),
            new(nameof(ChartKind.Scatter), Strings.ChartScatter),
            new(nameof(ChartKind.Pie), Strings.ChartPie),
        ];
        _kind = Kinds[0];
    }

    /// <summary>Kinds of chart.</summary>
    public IReadOnlyList<ChoiceItem> Kinds { get; }

    /// <summary>Columns for the X axis.</summary>
    public ObservableCollection<ChoiceItem> Categories { get; } = [];

    /// <summary>Columns that can be series.</summary>
    public ObservableCollection<ChartColumnViewModel> Values { get; } = [];

    /// <summary>Kind chosen.</summary>
    [ObservableProperty]
    private ChoiceItem _kind;

    /// <summary>Column of the X axis.</summary>
    [ObservableProperty]
    private ChoiceItem? _category;

    /// <summary>The chart, or <c>null</c> when it cannot be drawn.</summary>
    [ObservableProperty]
    private ChartModel? _model;

    /// <summary>Why the chart cannot be drawn.</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>What the chart is about and what it left out.</summary>
    [ObservableProperty]
    private string _note = string.Empty;

    /// <summary>The chart as a table.</summary>
    [ObservableProperty]
    private IReadOnlyList<ChartRowViewModel> _table = [];

    partial void OnKindChanged(ChoiceItem value) => Build();

    partial void OnCategoryChanged(ChoiceItem? value) => Build();

    /// <summary>Reads the columns and rows of the grid again.</summary>
    internal void Refresh()
    {
        if (!_columnNames.SequenceEqual(_grid.Columns))
        {
            _loading = true;
            _columnNames = [.. _grid.Columns];
            Categories.Clear();
            foreach (var value in Values)
            {
                value.PropertyChanged -= OnValueChanged;
            }

            Values.Clear();
            for (var i = 0; i < _columnNames.Count; i++)
            {
                Categories.Add(new ChoiceItem(i.ToString(CultureInfo.InvariantCulture), _columnNames[i]));
                var column = new ChartColumnViewModel(i, _columnNames[i]);
                column.PropertyChanged += OnValueChanged;
                Values.Add(column);
            }

            Category = Categories.FirstOrDefault();

            // The first column of numbers that is not the X axis starts checked.
            var first = _grid.Rows.FirstOrDefault()?.Raw;
            if (first is not null && Values.FirstOrDefault(v => v.Index > 0 && v.Index < first.Count && first[v.Index] is int or long or decimal or double or float or short) is { } numeric)
            {
                numeric.IsSelected = true;
            }

            _loading = false;
        }

        Build();
    }

    private void OnValueChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Build();

    private void Build()
    {
        if (_loading || Category is null)
        {
            return;
        }

        var rows = _grid.Rows.Where(r => r.Raw is not null).Select(r => r.Raw!).ToList();
        var scope = _grid.ScopeNote ?? Strings.Format(Strings.ChartScopeRows, rows.Count);
        var built = ChartBuilder.Build(
            Enum.Parse<ChartKind>(Kind.Value),
            _columnNames,
            rows,
            int.Parse(Category.Value, CultureInfo.InvariantCulture),
            [.. Values.Where(v => v.IsSelected).Select(v => v.Index)]);
        if (built.IsFailure)
        {
            Model = null;
            Table = [];
            Error = Messages.Translate(built.Error!.Message);
            Note = scope;
            return;
        }

        Error = null;
        Model = built.Value.Model;
        Note = string.Join(" ", built.Value.Notes.Select(n => Messages.Translate(n)).Prepend(scope));
        Table = Describe(built.Value.Model);
    }

    private static List<ChartRowViewModel> Describe(ChartModel model)
    {
        var rows = new List<ChartRowViewModel>();
        var total = model.Kind == ChartKind.Pie ? model.Series[0].Values.Sum(v => v ?? 0) : 0;
        for (var s = 0; s < model.Series.Count; s++)
        {
            var series = model.Series[s];
            var label = $"{s + 1}. {series.Name}";
            for (var i = 0; i < model.Categories.Count; i++)
            {
                var value = series.Values[i] is { } number ? number.ToString("#,0.######", CultureInfo.CurrentCulture) : Strings.WorkspaceNull;
                if (total > 0 && series.Values[i] is { } part)
                {
                    value += " (" + (part / total).ToString("P1", CultureInfo.CurrentCulture) + ")";
                }

                // The slices of a pie are numbered in the drawing as their rows here.
                rows.Add(new ChartRowViewModel(model.Kind == ChartKind.Pie ? $"{i + 1}. {model.Categories[i]}" : model.Categories[i], label, value));
            }
        }

        return rows;
    }
}
