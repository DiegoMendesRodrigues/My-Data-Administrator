using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.TableDesigner;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Edits one column; closes with <c>true</c> when confirmed.</summary>
public partial class ColumnWindow : Window
{
    /// <summary>Creates an empty window, for the designer.</summary>
    public ColumnWindow() => InitializeComponent();

    /// <summary>Creates the window for a draft of a column, offering what <paramref name="table"/> says the database has.</summary>
    public ColumnWindow(DesignColumn column, TableDesignerViewModel table)
        : this()
    {
        ArgumentNullException.ThrowIfNull(table);
        var types = this.FindControl<ComboBox>("ColumnType")!;
        types.ItemsSource = table.Types;
        DataContext = column;
        this.FindControl<CheckBox>("ColumnAutoIncrement")!.IsEnabled = table.HasIdentity;
        this.FindControl<TextBox>("ColumnComment")!.IsEnabled = table.HasColumnComment;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
