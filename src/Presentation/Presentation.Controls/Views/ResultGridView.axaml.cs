using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>
/// Read-only grid of one result page, over the virtualized <see cref="DataGrid"/> (ADR-MDA-017). The columns
/// are not known until a query runs, so they are rebuilt here when the view model's columns change.
/// </summary>
public partial class ResultGridView : UserControl
{
    private ResultGridViewModel? _model;

    /// <summary>Creates the view.</summary>
    public ResultGridView()
    {
        InitializeComponent();
        ListenCellMenu();
        ValueImage.Failed += (_, _) => _model?.Preview.ImageFailed();
        // The bar above the grid (row form, import, pending changes) scrolls instead of pushing over the grid and the footer.
        SizeChanged += (_, e) => BrowserScroll.MaxHeight = Math.Max(90, e.NewSize.Height - 130);
        DataContextChanged += (_, _) => Attach();
        ChartResult.SizeChanged += (_, _) => FitChart();
        Chart.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                FitChart();
            }
        };
        Grid.Sorting += OnSorting;
        Grid.LoadingRow += (_, e) =>
        {
            e.Row.Classes.Set("odd", e.Row.Index % 2 == 1);
            e.Row.Header = new TextBlock
            {
                Text = (e.Row.Index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture),
                FontSize = 11,
                Margin = new Avalonia.Thickness(6, 0),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            };
        };
        Grid.AddHandler(DoubleTappedEvent, OnCellDoubleTapped, handledEventsToo: true);
        ValueBox.AddHandler(KeyDownEvent, OnValueKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ResultSizeBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitResultSize();
                e.Handled = true;
            }
        };
        ResultSizeBox.LostFocus += (_, _) => CommitResultSize();
        Grid.SelectionChanged += (_, _) =>
        {
            if (_model is not null)
            {
                _model.SelectedRows = [.. Grid.SelectedItems.OfType<ResultRowViewModel>()];
            }
        };
        Grid.CurrentCellChanged += (_, _) =>
        {
            if (_model is not null && Grid.CurrentColumn is { } current)
            {
                _model.CurrentColumn = Grid.Columns.IndexOf(current);
            }
        };
    }

    // The chart takes what is left of the result area under its choices, so it is whole at the usual height; the table
    // below it is reached by scrolling.
    private void FitChart()
    {
        if (ChartResult.Bounds.Height > 0 && Chart.IsVisible)
        {
            var height = Math.Floor(Math.Clamp(ChartResult.Bounds.Height - Chart.Bounds.Y - 8, Chart.MinHeight, 460));
            if (Math.Abs(height - Chart.Height) >= 1)
            {
                Chart.Height = height;
            }
        }
    }

    private void CommitResultSize()
    {
        if (_model is not null && ResultSizeBox.Text != _model.ResultSizeText)
        {
            _model.ResultSizeText = ResultSizeBox.Text ?? string.Empty;
        }
    }

    // A double click on a cell edits its value in the value panel.
    private void OnCellDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<DataGridCell>(includeSelf: true) is not null)
        {
            _model?.EditCellCommand.Execute(null);
        }
    }

    private void OnValueKeyDown(object? sender, KeyEventArgs e)
    {
        if (_model is not { CanEditValue: true })
        {
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            _model.ApplyValueCommand.Execute(null);
            Grid.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _model.RevertValueCommand.Execute(null);
            Grid.Focus();
            e.Handled = true;
        }
    }

    private void OnValueFocusRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        ValueBox.Focus();
        ValueBox.SelectAll();
    });

    private void OnCustomizeFiltersAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => _ = ShowFiltersAsync(onCurrentColumn: false);

    // Opened from a cell, the window starts narrowed to its column.
    private async Task ShowFiltersAsync(bool onCurrentColumn)
    {
        if (_model is { } model && TopLevel.GetTopLevel(this) is Window owner)
        {
            var filter = model.CreateFilter();
            if (onCurrentColumn && model.CurrentColumn >= 0 && model.CurrentColumn < model.Columns.Count)
            {
                filter.Search = model.Columns[model.CurrentColumn];
            }

            await new ResultFilterWindow { DataContext = filter }.ShowDialog(owner);
        }
    }

    private void OnColumnLayoutChanged(object? sender, EventArgs e) => ApplyColumnLayout();

    // Hidden columns disappear; pinned ones go to the left and do not scroll.
    private void ApplyColumnLayout()
    {
        if (_model is null || _model.ColumnSettings.Count != Grid.Columns.Count)
        {
            return;
        }

        var position = 0;
        foreach (var setting in _model.ColumnSettings.OrderByDescending(s => s.IsPinned))
        {
            Grid.Columns[setting.Index].IsVisible = setting.IsVisible;
            Grid.Columns[setting.Index].DisplayIndex = position++;
        }

        Grid.FrozenColumnCount = _model.ColumnSettings.Count(s => s.IsPinned && s.IsVisible);
    }

    private async void OnDeleteRowClickAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model?.Editor is not { } editor || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        if (_model.SelectedRow is null || await new ConfirmWindow(Strings.DeleteRowTitle, Strings.DeleteRowQuestion, Strings.EditDeleteRow).ShowDialog<bool>(owner))
        {
            editor.DeleteSelectedNowCommand.Execute(null);
        }
    }

    private async void OnPasteCellsClickAsync(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model?.Browser is not { } browser || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard);
        if (!string.IsNullOrEmpty(text))
        {
            var column = Grid.CurrentColumn is { } current ? Grid.Columns.IndexOf(current) : -1;
            browser.PasteCells(text, column >= 0 ? column : null);
        }
    }

    private void Attach()
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
            _model.ValueFocusRequested -= OnValueFocusRequested;
            _model.ColumnLayoutChanged -= OnColumnLayoutChanged;
            _model.AnalysisRequested -= OnAnalysisRequested;
        }

        _model = DataContext as ResultGridViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
            _model.ValueFocusRequested += OnValueFocusRequested;
            _model.ColumnLayoutChanged += OnColumnLayoutChanged;
            _model.AnalysisRequested += OnAnalysisRequested;
        }

        Grid.CanUserSortColumns = _model?.CanSort == true;
        RebuildColumns();
        MakeRoomForDrawing();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ResultGridViewModel.IsChartView) or nameof(ResultGridViewModel.IsMapView))
        {
            MakeRoomForDrawing();
        }

        if (e.PropertyName == nameof(ResultGridViewModel.Columns))
        {
            RebuildColumns();
        }
        else if (e.PropertyName == nameof(ResultGridViewModel.SelectedRow) && _model?.SelectedRow is { } row)
        {
            Grid.ScrollIntoView(row, null);
        }
    }

    private void MakeRoomForDrawing() => this.FindAncestorOfType<SessionWorkspaceView>()
        ?.MakeRoomForDrawing(_model is { IsChartView: true } or { IsMapView: true });

    private void RebuildColumns()
    {
        var grid = Grid;
        grid.Columns.Clear();
        if (_model is null)
        {
            return;
        }

        for (var i = 0; i < _model.Columns.Count; i++)
        {
            var index = i;
            var name = _model.Columns[i];
            grid.Columns.Add(new DataGridTemplateColumn
            {
                Header = Header(name, index < _model.ColumnIcons.Count ? _model.ColumnIcons[index] : "Text"),
                Tag = name,
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                MinWidth = 140,
                CanUserSort = _model.CanSort,
                CellTemplate = new FuncDataTemplate<ResultRowViewModel>((row, _) => new TextBlock
                {
                    Text = row is not null && index < row.Cells.Count ? row.Cells[index] : string.Empty,
                    TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Margin = new Avalonia.Thickness(8, 0),
                }),
            });
        }

        ApplyColumnLayout();
    }

    private static StackPanel Header(string name, string icon)
    {
        var header = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4 };
        var picture = new PathIcon { Width = 13, Height = 13, Data = IconConverter.Instance.Convert(icon, typeof(Geometry), null, System.Globalization.CultureInfo.InvariantCulture) as Geometry };
        picture[!PathIcon.ForegroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("IconBlueBrush");
        header.Children.Add(picture);
        header.Children.Add(new TextBlock { Text = name });
        return header;
    }

    private void OnSorting(object? sender, DataGridColumnEventArgs e)
    {
        // The server sorts: the grid only holds one page, so sorting it in memory would be wrong.
        if (_model?.Browser is { } browser && e.Column.Tag is string column)
        {
            browser.SortCommand.Execute(column);
        }
    }
}
