using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Controls.Services;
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
        Grid.LoadingRow += (_, e) => e.Row.Header = new TextBlock
        {
            Text = (e.Row.Index + 1).ToString(System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            Margin = new Avalonia.Thickness(6, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        Grid.CurrentCellChanged += (_, _) =>
        {
            if (_model is not null && Grid.CurrentColumn is { } current)
            {
                _model.CurrentColumn = Grid.Columns.IndexOf(current);
            }
        };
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
                Header = Header(name, index < _model.ColumnIcons.Count ? _model.ColumnIcons[index] : "Text"),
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
