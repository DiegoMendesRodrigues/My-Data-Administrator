using Avalonia.Controls;
using Avalonia.Input;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Arquivo, Preferências.</summary>
public partial class PreferencesWindow : Window
{
    private PreferencesViewModel? _preferences;

    /// <summary>Creates the window.</summary>
    public PreferencesWindow()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _preferences = DataContext as PreferencesViewModel;
        if (_preferences is not null)
        {
            _preferences.CancelCommand.Execute(null);
            _preferences.Closing += OnCloseRequested;
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        if (_preferences is not null)
        {
            _preferences.Closing -= OnCloseRequested;

            // Closing without saving gives the changes up.
            _preferences.CancelCommand.Execute(null);
        }

        base.OnClosed(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();
}
