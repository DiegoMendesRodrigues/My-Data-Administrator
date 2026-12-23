using Avalonia;
using Avalonia.Controls;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Opens every window and message box in the middle of the screen it is on.</summary>
public static class WindowCentering
{
    private static bool _registered;

    /// <summary>Applies to every window opened from now on; calling it again does nothing.</summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (window.WindowState != WindowState.Normal)
            {
                return;
            }

            Center(window);

            // A window that grows with its content stays in the middle; one the user resized is left where it is.
            window.SizeChanged += (_, _) =>
            {
                if (window.SizeToContent != SizeToContent.Manual)
                {
                    Center(window);
                }
            };
        });
    }

    /// <summary>The corner that puts a window of <paramref name="size"/> pixels in the middle of <paramref name="area"/>.</summary>
    public static PixelPoint Corner(PixelRect area, PixelSize size) =>
        new(area.X + Math.Max(0, (area.Width - size.Width) / 2), area.Y + Math.Max(0, (area.Height - size.Height) / 2));

    private static void Center(Window window)
    {
        if ((window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary) is not { } screen)
        {
            return;
        }

        var size = window.FrameSize ?? window.ClientSize;
        window.Position = Corner(screen.WorkingArea, PixelSize.FromSize(size, screen.Scaling));
    }
}
