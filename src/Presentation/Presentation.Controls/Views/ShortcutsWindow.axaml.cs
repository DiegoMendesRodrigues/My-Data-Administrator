using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyDataAdministrator.Presentation.Controls.Services;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Ajuda, Teclas de atalho: lists the functions and reads the keys the user chooses.</summary>
public partial class ShortcutsWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ShortcutsWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyPressedAsync, RoutingStrategies.Tunnel);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ShortcutsViewModel shortcuts)
        {
            LeftShortcuts.ItemsSource = shortcuts.Groups.Where((_, index) => index % 2 == 0).ToList();
            RightShortcuts.ItemsSource = shortcuts.Groups.Where((_, index) => index % 2 == 1).ToList();
        }
    }

    private async void OnKeyPressedAsync(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ShortcutsViewModel { Capturing: not null } shortcuts)
        {
            return;
        }

        // While capturing, the keys are only the answer: Esc does not close the window, Enter does not press a button.
        e.Handled = true;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            shortcuts.Clear();
        }
        else if (ShortcutGestures.FromKey(e) is { } gesture)
        {
            await shortcuts.AssignAsync(gesture);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
