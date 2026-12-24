using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The tab of a user or role (ADR-MDA-069).</summary>
public partial class PrincipalView : UserControl
{
    private PrincipalViewModel? _model;

    /// <summary>Creates the view.</summary>
    public PrincipalView() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as PrincipalViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    // "Save" is at the bottom of the form and the SQL at the top: show it.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PrincipalViewModel.PreviewScript) && _model?.PreviewScript is not null)
        {
            Dispatcher.UIThread.Post(() => this.FindControl<Border>("PrincipalPreview")?.BringIntoView(), DispatcherPriority.Background);
        }
    }
}
