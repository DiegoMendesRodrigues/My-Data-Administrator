using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Application.Abstractions.Spatial;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Preview;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A page of rows formatted for display; for an opened table it is replaced page by page.</summary>
public sealed partial class ResultGridViewModel : ViewModelBase
{
    private const int MaxCellLength = 500;
    private const int MaxBinaryBytes = 32;
    private const int MaxValueBytes = 8192;

    /// <summary>Formats a result page; <paramref name="title"/> is the table it came from, when there is only one.</summary>
    public ResultGridViewModel(int index, QueryResultPageDto page, string? title = null)
    {
        Title = title ?? Strings.Format(Strings.WorkspaceResultSet, index);
        Columns = [];
        Show(page);
    }

    /// <summary>Creates the grid of an opened table or view.</summary>
    internal ResultGridViewModel(string title, TableBrowserViewModel browser)
    {
        Title = title;
        Browser = browser;
        Statement = title;
        Listen(browser);
        Columns = [];
        Rows = [];
        MoreRowsText = string.Empty;
    }

    /// <summary>Creates the result tab of an estimated plan.</summary>
    internal ResultGridViewModel(string title, PlanViewModel plan, string statement)
    {
        Title = title;
        Plan = plan;
        Statement = statement;
        Columns = [];
        Rows = [];
        MoreRowsText = string.Empty;
    }

    /// <summary>The plan this tab shows instead of rows.</summary>
    public PlanViewModel? Plan { get; }

    /// <summary>Whether the tab shows a plan.</summary>
    public bool IsPlan => Plan is not null;

    /// <summary>Whether the tab shows rows.</summary>
    public bool IsGrid => Plan is null;

    /// <summary>Tab header.</summary>
    public string Title { get; }

    /// <summary>The paging, sort and filter controls, when this grid shows an opened table or view.</summary>
    public TableBrowserViewModel? Browser { get; }

    /// <summary>Export of this result or table to a file; <c>null</c> when it cannot be exported.</summary>
    public ExportViewModel? Export { get; internal set; }

    /// <summary>Whether the grid can be exported.</summary>
    public bool CanExport => Export is not null;

    /// <summary>Closes the tab of this result.</summary>
    public System.Windows.Input.ICommand? CloseTab { get; internal set; }

    /// <summary>Whether the opened table could not be read; the view then shows only why and "try again".</summary>
    public bool LoadFailed => Browser is { LoadFailed: true };

    /// <summary>Whether the filter bar of an opened table shows.</summary>
    public bool ShowBrowserBar => Browser is { LoadFailed: false };

    internal void RaiseLoadState()
    {
        OnPropertyChanged(nameof(LoadFailed));
        OnPropertyChanged(nameof(ShowBrowserBar));
    }

    /// <summary>Whether the user can sort by the column headers (only opened tables, sorted by the server).</summary>
    public bool CanSort => Browser is not null;

    /// <summary>The row selected in the grid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordFields))]
    [NotifyPropertyChangedFor(nameof(ValueText))]
    private ResultRowViewModel? _selectedRow;

    /// <summary>Column of the current cell, for the value panel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueText))]
    private int _currentColumn;

    /// <summary>Whether the rows show as a grid.</summary>
    [ObservableProperty]
    private bool _isGridView = true;

    /// <summary>Whether the rows show as text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlainText))]
    private bool _isTextView;

    /// <summary>Whether the selected row shows field by field.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordFields))]
    private bool _isRecordView;

    /// <summary>Icon name of the type of each column.</summary>
    public IReadOnlyList<string> ColumnIcons { get; private set; } = [];

    /// <summary>The page as tab-separated text; empty unless the text view is open.</summary>
    public string PlainText => IsTextView
        ? string.Join('\n', Rows.Select(r => string.Join('\t', r.Cells)).Prepend(string.Join('\t', Columns)))
        : string.Empty;

    /// <summary>The selected row (or the first), field by field.</summary>
    public IReadOnlyList<RecordFieldViewModel> RecordFields => IsRecordView && (SelectedRow ?? Rows.FirstOrDefault()) is { } row
        ? [.. Columns.Select((name, i) => new RecordFieldViewModel(name, i < row.Cells.Count ? row.Cells[i] : string.Empty))]
        : [];

    /// <summary>The whole value of the current cell.</summary>
    public string ValueText => SelectedRow is { } row && CurrentColumn >= 0 && CurrentColumn < row.Cells.Count
        ? row.Raw is { } values && CurrentColumn < values.Count ? Full(values[CurrentColumn]) : row.Cells[CurrentColumn]
        : string.Empty;

#pragma warning disable CA1822 // Bound from XAML.
    /// <summary>Text view label.</summary>
    public string TextViewText => Strings.ResultViewText;

    /// <summary>Value panel label.</summary>
    public string ValuePanelText => Strings.ResultValue;
#pragma warning restore CA1822

    /// <summary>Label of the button that reads the table again.</summary>
#pragma warning disable CA1822 // Bound from XAML.
    public string RetryText => Strings.ResultRetry;
#pragma warning restore CA1822

    [RelayCommand]
    private void SetView(string view)
    {
        IsGridView = view == "grid";
        IsTextView = view == "text";
        IsRecordView = view == "record";
        IsChartView = view == "chart";
        IsMapView = view == "map";
        if (IsChartView)
        {
            Chart.Refresh();
        }

        if (IsMapView)
        {
            Map.Refresh();
        }
    }

    private static string Full(object? value) => value switch
    {
        null => Strings.WorkspaceNull,
        SpatialValue shape => shape.ToShortText(TextFormats.MaxTextLength),
        byte[] bytes => "0x" + Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, MaxValueBytes))) + (bytes.Length > MaxValueBytes ? "…" : string.Empty),
        IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Column names.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _columns = [];

    /// <summary>Rows with formatted cells.</summary>
    [ObservableProperty]
    private IReadOnlyList<ResultRowViewModel> _rows = [];

    /// <summary>Whether the result set has more rows than shown.</summary>
    [ObservableProperty]
    private bool _hasMoreRows;

    /// <summary>Notice shown when rows were cut.</summary>
    [ObservableProperty]
    private string _moreRowsText = string.Empty;

    /// <summary>Formats a provider value for a grid cell.</summary>
    public static string Format(object? value)
    {
        var text = value switch
        {
            null => Strings.WorkspaceNull,
            SpatialValue shape => shape.ToShortText(MaxCellLength),
            byte[] bytes => "0x" + Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, MaxBinaryBytes)))
                + (bytes.Length > MaxBinaryBytes ? "…" : string.Empty),
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? string.Empty,
        };

        // A line ending takes two characters at most: what comes after this never shows.
        if (text.Length > (MaxCellLength + 1) * 2)
        {
            text = text[..((MaxCellLength + 1) * 2)];
        }

        text = text.ReplaceLineEndings(" ");
        return text.Length > MaxCellLength ? text[..MaxCellLength] + "…" : text;
    }

    /// <summary>Shows <paramref name="page"/>, replacing the rows and, if they changed, the columns.</summary>
    internal void Show(QueryResultPageDto page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var names = page.Columns.Select(c => c.Name).ToArray();
        var rows = page.Rows.Select(r => new ResultRowViewModel(r)).ToArray();
        ColumnIcons = [.. page.Columns.Select(c => MetadataNodeViewModel.ColumnIcon(c.DataType))];
        _allRows = rows;
        SelectedRow = null;
        var sameColumns = names.AsSpan().SequenceEqual(Columns.ToArray());
        if (!sameColumns)
        {
            ResetSettings(names);
        }

        Rows = rows;
        if (!sameColumns)
        {
            Columns = names;
        }
        else if (Browser is null && HasFilters)
        {
            FilterLoadedRows();
        }

        HasMoreRows = page.HasMoreRows && Browser is null;
        MoreRowsText = Strings.Format(Strings.WorkspaceMoreRows, rows.Length);
        OnPropertyChanged(nameof(PlainText));
        OnPropertyChanged(nameof(RecordFields));
    }
}

/// <summary>One row of a result.</summary>
/// <param name="raw">The values as read.</param>
public sealed class ResultRowViewModel(IReadOnlyList<object?> raw)
{
    private IReadOnlyList<string>? _cells;

    /// <summary>Cell texts, in column order; written the first time they are asked for, as the grid only draws the rows on screen.</summary>
    public IReadOnlyList<string> Cells => _cells ??= [.. raw.Select(ResultGridViewModel.Format)];

    /// <summary>The values as read, for editing, filtering and the value panel.</summary>
    public IReadOnlyList<object?> Raw => raw;
}

/// <summary>A field of the record view.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Value">Cell text.</param>
public sealed record RecordFieldViewModel(string Name, string Value);
