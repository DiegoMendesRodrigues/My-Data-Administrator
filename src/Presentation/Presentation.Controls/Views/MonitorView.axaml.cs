using Avalonia.Controls;
using Avalonia.Threading;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The Sessions page: sessions and lock waits of the server.</summary>
public partial class MonitorView : UserControl
{
    /// <summary>Creates the view.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    /// <summary>Loads the page and reads again every five seconds while it is asked to.</summary>
    public MonitorView()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) =>
        {
            if (IsEffectivelyVisible && DataContext is MonitorViewModel model)
            {
                await model.AutoRefreshTickAsync();
            }
        };
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }
}
