using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.Resources;
using MyDataAdministrator.Presentation.ViewModels.Snippets;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The code templates: those of the user and the built-in ones.</summary>
public partial class SnippetsWindow : Window
{
    /// <summary>Creates the window.</summary>
    public SnippetsWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _ = (DataContext as SnippetsViewModel)?.LoadAsync();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnDeleteClickAsync(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SnippetsViewModel { Selected: { BuiltIn: false } row } model
            && await new ConfirmWindow(Strings.SnippetTitle, Strings.Format(Strings.SnippetDeleteConfirm, row.Abbreviation), Strings.SnippetDelete).ShowDialog<bool>(this))
        {
            await model.DeleteAsync();
        }
    }
}
