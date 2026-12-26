using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The icon of a dialog or of a confirmation. The text beside it always says the same, so the icon is never the only signal.</summary>
internal static class DialogIcon
{
    public const string Success = "Success";
    public const string Failure = "Failure";
    public const string Warning = "Warning";

    public static PathIcon Create(string kind)
    {
        var icon = new PathIcon { Name = "DialogIcon" + kind, Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Top };
        var brush = kind == Success ? "IconGreenBrush" : kind == Failure ? "IconRedBrush" : "IconOrangeBrush";
        if (Avalonia.Application.Current is { } app)
        {
            if (app.TryGetResource("Icon" + kind, app.ActualThemeVariant, out var data))
            {
                icon.Data = data as Geometry;
            }

            if (app.TryGetResource(brush, app.ActualThemeVariant, out var color) && color is IBrush paint)
            {
                icon.Foreground = paint;
            }
        }

        return icon;
    }
}
