using Avalonia.Controls;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>New-connection form.</summary>
public partial class ConnectionEditorView : UserControl
{
    /// <summary>Creates the view.</summary>
    public ConnectionEditorView() => InitializeComponent();

    private void OnConnectorDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e) =>
        (DataContext as MyDataAdministrator.Presentation.ViewModels.Pages.ConnectionEditorViewModel)?.NextCommand.Execute(null);
}
