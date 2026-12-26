using Avalonia.Controls;
using Avalonia.Input;
using MyDataAdministrator.Presentation.ViewModels.Search;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The "Search the database" page.</summary>
public partial class SearchView : UserControl
{
    /// <summary>Creates the view.</summary>
    public SearchView() => InitializeComponent();

    private void OnObjectOpened(object? sender, TappedEventArgs e) => Run((DataContext as SearchViewModel)?.OpenObjectCommand);

    private void OnFindingOpened(object? sender, TappedEventArgs e) => Run((DataContext as SearchViewModel)?.OpenFindingCommand);

    private void OnObjectKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Run((DataContext as SearchViewModel)?.OpenObjectCommand);
        }
    }

    private void OnFindingKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Run((DataContext as SearchViewModel)?.OpenFindingCommand);
        }
    }

    private static void Run(System.Windows.Input.ICommand? command)
    {
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }
    }
}
