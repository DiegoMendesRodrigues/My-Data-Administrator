using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDataAdministrator.Application.Contracts.Queries;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>A page of rows formatted for display; for an opened table it is replaced page by page.</summary>
public sealed partial class ResultGridViewModel : ViewModelBase
{
    private const int MaxCellLength = 500;
    private const int MaxBinaryBytes = 32;

    /// <summary>Formats a result page.</summary>
    public ResultGridViewModel(int index, QueryResultPageDto page)
    {
        Title = Strings.Format(Strings.WorkspaceResultSet, index);
        Show(page);
    }

    /// <summary>Creates the grid of an opened table or view.</summary>
    internal ResultGridViewModel(string title, TableBrowserViewModel browser)
    {
        Title = title;
        Browser = browser;
        Columns = [];
        Rows = [];
        MoreRowsText = string.Empty;
    }

    /// <summary>Tab header.</summary>
    public string Title { get; }

    /// <summary>The paging, sort and filter controls, when this grid shows an opened table or view.</summary>
    public TableBrowserViewModel? Browser { get; }

    /// <summary>Export of this result or table to a file; <c>null</c> when it cannot be exported.</summary>
    public ExportViewModel? Export { get; internal set; }

    /// <summary>Opens the source table of this result in an editable grid; <c>null</c> when the result does not lead to one table.</summary>
    public System.Windows.Input.ICommand? EditSource { get; internal set; }

    /// <summary>Whether <see cref="EditSource"/> is available.</summary>
    public bool CanEditSource => EditSource is not null;

    /// <summary>Label of <see cref="EditSource"/>.</summary>
    public string EditSourceText => Strings.WorkspaceEditSource;

    /// <summary>Whether the grid can be exported.</summary>
    public bool CanExport => Export is not null;

    /// <summary>Whether the user can sort by the column headers (only opened tables, sorted by the server).</summary>
    public bool CanSort => Browser is not null;

    /// <summary>The row selected in the grid.</summary>
    [ObservableProperty]
    private ResultRowViewModel? _selectedRow;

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
            byte[] bytes => "0x" + Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, MaxBinaryBytes)))
                + (bytes.Length > MaxBinaryBytes ? "…" : string.Empty),
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
            _ => value.ToString() ?? string.Empty,
        };

        text = text.ReplaceLineEndings(" ");
        return text.Length > MaxCellLength ? text[..MaxCellLength] + "…" : text;
    }

    /// <summary>Shows <paramref name="page"/>, replacing the rows and, if they changed, the columns.</summary>
    internal void Show(QueryResultPageDto page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var names = page.Columns.Select(c => c.Name).ToArray();
        var rows = page.Rows.Select(r => new ResultRowViewModel([.. r.Select(Format)], Browser is null ? null : r)).ToArray();
        Rows = rows;
        if (!names.AsSpan().SequenceEqual(Columns.ToArray()))
        {
            Columns = names;
        }

        HasMoreRows = page.HasMoreRows && Browser is null;
        MoreRowsText = Strings.Format(Strings.WorkspaceMoreRows, rows.Length);
    }
}

/// <summary>One row of formatted cells.</summary>
/// <param name="Cells">Cell texts, in column order.</param>
/// <param name="Raw">The values as read, for editing; <c>null</c> when the grid is not editable.</param>
public sealed record ResultRowViewModel(IReadOnlyList<string> Cells, IReadOnlyList<object?>? Raw = null);
