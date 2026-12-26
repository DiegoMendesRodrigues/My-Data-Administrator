using Avalonia.Controls;
using MyDataAdministrator.Presentation.ViewModels.Items;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Editing one document or key: content, confirmation and state (component C7 of the Phase 11 plan).</summary>
public partial class ItemEditWindow : Window
{
    /// <summary>Creates the window.</summary>
    public ItemEditWindow() => InitializeComponent();

    /// <summary>Shows <paramref name="item"/> and reads it, until the user closes the window.</summary>
    public static async Task ShowAsync(Window owner, ItemEditViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var window = new ItemEditWindow { DataContext = item };
        void OnClose(object? sender, EventArgs e) => window.Close();
        item.CloseRequested += OnClose;
        window.Opened += async (_, _) => await item.LoadAsync();
        try
        {
            await window.ShowDialog(owner);
        }
        finally
        {
            item.CloseRequested -= OnClose;
        }
    }
}
