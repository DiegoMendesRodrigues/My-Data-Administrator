using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.ViewModels.Charts;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>Grouping, calculations and the chart view of the grid (RF-MDA-037, ADR-MDA-075).</summary>
public sealed partial class ResultGridViewModel
{
    private ChartViewModel? _chart;

    /// <summary>Grouping and calculations over this result; <c>null</c> where there are no rows to calculate.</summary>
    public AnalysisViewModel? Analysis { get; internal set; }

    /// <summary>The rows selected in the grid, told by the view.</summary>
    public IReadOnlyList<ResultRowViewModel> SelectedRows { get; set; } = [];

    /// <summary>What a calculated result covers and what it left out; <c>null</c> for ordinary results.</summary>
    public string? ScopeNote { get; internal set; }

    /// <summary>Whether the header shows <see cref="ScopeNote"/>.</summary>
    public bool HasScopeNote => ScopeNote is not null;

    /// <summary>Whether the rows show as a chart.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValuePanel))]
    private bool _isChartView;

    /// <summary>The chart of the rows shown.</summary>
    public ChartViewModel Chart => _chart ??= new ChartViewModel(this);

    /// <summary>Raised when the user asks to group: the view opens the window.</summary>
    public event EventHandler? AnalysisRequested;

    [RelayCommand]
    private void Group()
    {
        if (Analysis is not null)
        {
            AnalysisRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void ShowChart()
    {
        if (IsGrid)
        {
            SetViewCommand.Execute("chart");
        }
    }

    partial void OnRowsChanged(IReadOnlyList<ResultRowViewModel> value)
    {
        SelectedRows = [];
        if (IsChartView)
        {
            Chart.Refresh();
        }

        RefreshMapAvailability();
    }
}
