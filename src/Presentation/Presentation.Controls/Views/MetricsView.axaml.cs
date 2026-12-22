using Avalonia.Controls;
using Avalonia.Threading;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The Monitoring page; refreshes by itself while it is on screen.</summary>
public partial class MetricsView : UserControl
{
    private DispatcherTimer? _timer;

    /// <summary>Creates the view.</summary>
    public MetricsView() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) =>
        {
            if (DataContext is MetricsViewModel vm && vm.RefreshCommand.CanExecute(null))
            {
                vm.RefreshCommand.Execute(null);
            }
        });
        _timer.Start();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _timer?.Stop();
        _timer = null;
        base.OnDetachedFromVisualTree(e);
    }
}
