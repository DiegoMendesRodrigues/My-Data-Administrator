using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The menu of a cell of the grid, and the same actions from the keyboard.</summary>
public partial class ResultGridView
{
    private bool _pressedOutsideCells;

    private void ListenCellMenu()
    {
        Grid.AddHandler(PointerPressedEvent, OnGridPointerPressed, RoutingStrategies.Tunnel);
        Grid.AddHandler(KeyDownEvent, OnGridKeyDown, RoutingStrategies.Tunnel);
    }

    // The menu acts on the cell under the pointer, so the right button chooses it first.
    private void OnGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Grid).Properties.IsRightButtonPressed)
        {
            return;
        }

        var cell = (e.Source as Visual)?.FindAncestorOfType<DataGridCell>(includeSelf: true);
        _pressedOutsideCells = cell is null;
        if (cell is not null)
        {
            SelectCell(cell);
        }
    }

    /// <summary>Makes <paramref name="cell"/> the current one; rows already selected stay selected.</summary>
    public void SelectCell(DataGridCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (_model is null || cell.FindAncestorOfType<DataGridRow>()?.DataContext is not { } row
            || DataGridColumn.GetColumnContainingElement(cell) is not { } column)
        {
            return;
        }

        if (!Grid.SelectedItems.Contains(row))
        {
            Grid.SelectedItem = row;
        }

        Grid.CurrentColumn = column;
        _model.CurrentColumn = Grid.Columns.IndexOf(column);
    }

    private void OnCellMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu menu || _model is not { SelectedRow: not null } model || _pressedOutsideCells)
        {
            e.Cancel = true;
            return;
        }

        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (ItemActionOf(item.Name) is not null)
            {
                item.IsVisible = item.Name!.EndsWith("Document", StringComparison.Ordinal)
                    ? model.Editor is { CanEditDocuments: true }
                    : model.Editor is { CanEditKeys: true };
                continue;
            }

            item.IsEnabled = item.Name switch
            {
                "CellPaste" => model.CanEditRows,
                "CellSort" => !model.HasPendingChanges,
                "CellFilter" => !model.HasPendingChanges,
                "CellClearFilters" => model.HasFilters && !model.HasPendingChanges,
                "CellEdit" => model.CanEditValue,
                "CellGroup" => model.Analysis is not null,
                "CellSaveValue" => model.CanSaveValue,
                "CellMap" => model.HasMapData,
                "CellExport" => model.Export is { IsExporting: false },
                "CellRefresh" => model.CanRefresh && !model.HasPendingChanges,
                _ => true,
            };
        }
    }

    // The editing of one document or key (ADR-MDA-080, ADR-MDA-081): the window reads the item again by its identity.
    private static string? ItemActionOf(string? name) => name is "CellEditDocument" or "CellNewDocument" or "CellDuplicateDocument"
        or "CellDeleteDocument" or "CellEditKey" or "CellKeyExpiry" or "CellDeleteKey" ? name : null;

    private async void OnCellItemAsync(object? sender, RoutedEventArgs e)
    {
        if (_model is { Editor: { } editor } model && ItemActionOf((sender as MenuItem)?.Name) is { } action
            && TopLevel.GetTopLevel(this) is Window owner && editor.Open(action, model.SelectedRow?.Raw) is { } item)
        {
            await ItemEditWindow.ShowAsync(owner, item);
        }
    }

    private void OnCellCopy(object? sender, RoutedEventArgs e) => _ = CopyCellAsync();

    private async Task CopyCellAsync()
    {
        if (_model is { } model && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, model.CopyText);
        }
    }

    private void OnCellFilter(object? sender, RoutedEventArgs e) => _ = ShowFiltersAsync(onCurrentColumn: true);

    private void OnCellClearFilters(object? sender, RoutedEventArgs e) => _model?.RemoveFiltersCommand.Execute(null);

    private void OnCellSaveValue(object? sender, RoutedEventArgs e) => _model?.ExportValueCommand.Execute(null);

    private void OnImageZoomIn(object? sender, RoutedEventArgs e) => ValueImage.Zoom(1.25);

    private void OnImageZoomOut(object? sender, RoutedEventArgs e) => ValueImage.Zoom(1 / 1.25);

    private void OnImageZoomFit(object? sender, RoutedEventArgs e) => ValueImage.FitToView();

    private void OnCellExport(object? sender, RoutedEventArgs e) => _model?.Export?.ExportCommand.Execute(null);

    private void OnCellSortAscending(object? sender, RoutedEventArgs e) => _ = _model?.SortByCurrentColumnAsync(descending: false);

    private void OnCellSortDescending(object? sender, RoutedEventArgs e) => _ = _model?.SortByCurrentColumnAsync(descending: true);

    private void OnCellEdit(object? sender, RoutedEventArgs e) => _model?.EditCellCommand.Execute(null);

    private void OnCellRefresh(object? sender, RoutedEventArgs e) => _model?.RefreshCommand.Execute(null);

    // Ctrl+C copies the cell when one row is selected; several rows are still copied whole by the grid.
    private void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (_model is not { SelectedRow: not null } model)
        {
            return;
        }

        switch (e.Key, e.KeyModifiers)
        {
            case (Key.C, KeyModifiers.Control) when Grid.SelectedItems.Count == 1:
                _ = CopyCellAsync();
                break;
            case (Key.V, KeyModifiers.Control) when model.CanEditRows:
                OnPasteCellsClickAsync(this, new RoutedEventArgs());
                break;
            case (Key.F5, KeyModifiers.None) when model.CanRefresh:
                model.RefreshCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
