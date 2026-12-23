using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The "new table" screen.</summary>
public partial class TableDesignerView : UserControl
{
    /// <summary>Creates the view.</summary>
    public TableDesignerView() => InitializeComponent();

    private async void OnAddAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TableDesignerViewModel { SelectedTab: TableDesignerViewModel.ColumnsTab } table)
        {
            await EditColumnAsync(table, isNew: true);
        }
        else
        {
            (DataContext as TableDesignerViewModel)?.AddItem();
        }
    }

    private async void OnEditAsync(object? sender, RoutedEventArgs e)
    {
        // The other lists are edited in their own cells.
        if (DataContext is TableDesignerViewModel { SelectedTab: TableDesignerViewModel.ColumnsTab, SelectedColumn: not null } table)
        {
            await EditColumnAsync(table, isNew: false);
        }
    }

    private async Task EditColumnAsync(TableDesignerViewModel table, bool isNew)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        var draft = table.DraftColumn(isNew);
        if (await new ColumnWindow(draft, table).ShowDialog<bool>(owner))
        {
            table.ApplyColumn(draft, isNew);
        }
    }
}
