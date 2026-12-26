using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDataAdministrator.Presentation.ViewModels.Map;

namespace MyDataAdministrator.Presentation.ViewModels.Workspaces;

/// <summary>The map view of the grid (RF-MDA-038, ADR-MDA-079).</summary>
public sealed partial class ResultGridViewModel
{
    private MapViewModel? _map;

    /// <summary>Whether the rows show on a map.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsValuePanel))]
    private bool _isMapView;

    /// <summary>Whether the rows have a spatial column or two numeric ones.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowMapCommand))]
    private bool _hasMapData;

    /// <summary>The shapes of the rows shown.</summary>
    public MapViewModel Map => _map ??= new MapViewModel(this);

    /// <summary>Whether the value of the current cell shows beside the rows; the chart and the map take the whole width.</summary>
    public bool ShowsValuePanel => !IsChartView && !IsMapView;

    internal ShapeReprojector? Reprojector { get; set; }

    [RelayCommand(CanExecute = nameof(HasMapData))]
    private void ShowMap()
    {
        if (IsGrid)
        {
            SetViewCommand.Execute("map");
        }
    }

    private void RefreshMapAvailability()
    {
        // Rows and columns are replaced one after the other: this waits until both belong to the same result.
        if (Rows.Count > 0 && Rows[0].Cells.Count != Columns.Count)
        {
            return;
        }

        HasMapData = Columns.Count > 0 && MapViewModel.CanMap(Columns, Rows);
        if (!IsMapView)
        {
            return;
        }

        if (HasMapData)
        {
            Map.Refresh();
        }
        else if (Rows.Count > 0)
        {
            SetViewCommand.Execute("grid");
        }
    }

    partial void OnColumnsChanged(IReadOnlyList<string> value) => RefreshMapAvailability();
}
