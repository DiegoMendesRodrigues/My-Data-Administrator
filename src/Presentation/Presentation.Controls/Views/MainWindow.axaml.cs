using Avalonia;
using Avalonia.Controls;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>Main window; its data context is the shell view model.</summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window.</summary>
    public MainWindow() => InitializeComponent();

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        FitToScreen();
    }

    /// <summary>
    /// At a high display scale (such as 150%) the fixed size can be taller than the usable screen, which
    /// pushes the top and bottom out of view; this shrinks the window to the area and centers it again.
    /// </summary>
    private void FitToScreen()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var (width, height) = WindowFit.Fit(Width, Height, area.Width, area.Height, screen.Scaling);
        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        if (width >= Width && height >= Height)
        {
            return;
        }

        Width = width;
        Height = height;
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - (int)(width * scaling)) / 2),
            area.Y + Math.Max(0, (area.Height - (int)(height * scaling)) / 2));
    }
}
