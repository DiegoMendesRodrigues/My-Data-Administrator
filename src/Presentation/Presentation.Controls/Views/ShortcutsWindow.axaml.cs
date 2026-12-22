using Avalonia.Controls;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.ViewModels.Infrastructure;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Ajuda, Teclas de atalho: what <see cref="ShortcutCatalog"/> lists.</summary>
public partial class ShortcutsWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ShortcutsWindow()
    {
        InitializeComponent();
        var groups = ShortcutCatalog.Groups;
        LeftShortcuts.ItemsSource = groups.Where((_, index) => index % 2 == 0).ToList();
        RightShortcuts.ItemsSource = groups.Where((_, index) => index % 2 == 1).ToList();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
