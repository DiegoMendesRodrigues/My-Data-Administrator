using Avalonia.Controls;
using MyDataAdministrator.Presentation.ViewModels.Pages;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>The AI page.</summary>
public partial class AiView : UserControl
{
    /// <summary>Creates the view.</summary>
    public AiView()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) =>
        {
            if (DataContext is AiViewModel viewModel)
            {
                await viewModel.LoadAsync();
            }
        };
    }
}
