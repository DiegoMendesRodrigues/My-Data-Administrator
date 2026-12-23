using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The ER diagram of the Model page on the whole screen; Esc or the button goes back.</summary>
public partial class DiagramWindow : Window
{
    /// <summary>Creates the window.</summary>
    public DiagramWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // The diagram fits itself once the window has its final size.
        Dispatcher.UIThread.Post(FullDiagram.FitToView, DispatcherPriority.Background);
        FullDiagram.Focus();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
