using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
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
        DataContextChanged += (_, _) => Attach();
        Grid.Sorting += OnSorting;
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
        }

        _model = DataContext as ResultGridViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        Grid.CanUserSortColumns = _model?.CanSort == true;
        RebuildColumns();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultGridViewModel.Columns))
        {
            RebuildColumns();
        }
    }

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
                Header = name,
                Tag = name,
                Width = new DataGridLength(180),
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
