using System.ComponentModel;
using Avalonia.Controls;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Renaming, emptying or dropping a table: the script, then the confirmation.</summary>
public partial class AdminActionWindow : Window
{
    /// <summary>Creates the window.</summary>
    public AdminActionWindow() => InitializeComponent();

    /// <summary>Shows the action in progress of <paramref name="workspace"/> until it is closed.</summary>
    public static async Task ShowAsync(Window owner, SessionWorkspaceViewModel workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (workspace.Admin is not { } action)
        {
            return;
        }

        var window = new AdminActionWindow { DataContext = action };
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SessionWorkspaceViewModel.Admin) && !ReferenceEquals(workspace.Admin, action))
            {
                window.Close();
            }
        }

        window.Opened += (_, _) =>
        {
            if (action.NeedsName && window.FindControl<TextBox>("AdminNameBox") is { } box)
            {
                box.Focus();
                box.SelectAll();
            }
        };
        workspace.PropertyChanged += OnChanged;
        try
        {
            await window.ShowDialog(owner);
        }
        finally
        {
            workspace.PropertyChanged -= OnChanged;
            if (ReferenceEquals(workspace.Admin, action))
            {
                action.CloseCommand.Execute(null);
            }
        }
    }
}
