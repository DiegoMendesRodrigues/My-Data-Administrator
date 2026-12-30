using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MyDataAdministrator.Application.Contracts.Appearance;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// Turns a language code of the preferences into a small drawing of the flag of its country; "follow the system" gets a
/// globe. The flags are drawn here, simplified, so there is no image file to ship.
/// </summary>
public sealed class LanguageFlagConverter : IValueConverter
{
    /// <summary>The shared instance.</summary>
    public static LanguageFlagConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        AppearanceSettingsDto.LanguagePortuguese => Brazil(),
        AppearanceSettingsDto.LanguageEnglish => UnitedStates(),
        AppearanceSettingsDto.LanguagePortuguesePortugal => Portugal(),
        AppearanceSettingsDto.LanguageSpanish => Spain(),
        AppearanceSettingsDto.LanguageGerman => Germany(),
        AppearanceSettingsDto.LanguageFrench => France(),
        AppearanceSettingsDto.LanguageSystem => Globe(),
        _ => null,
    };

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    private static DrawingImage Brazil() => Flag(
        Fill("#009B3A", "M0,0 H30 V20 H0 Z"),
        Fill("#FEDF00", "M15,2 L27.5,10 L15,18 L2.5,10 Z"),
        Fill("#002776", "M10.5,10 A4.5,4.5 0 1 1 19.5,10 A4.5,4.5 0 1 1 10.5,10 Z"),
        Fill("#FFFFFF", "M10.8,8.8 C13.8,8 17.3,9 19.4,11 L19.1,11.8 C16.8,10 13.6,9.2 10.6,9.8 Z"));

    private static DrawingImage UnitedStates()
    {
        var drawings = new List<Drawing> { Fill("#FFFFFF", "M0,0 H30 V20 H0 Z") };
        for (var stripe = 0; stripe < 7; stripe++)
        {
            var top = (stripe * 40.0 / 13).ToString("0.###", CultureInfo.InvariantCulture);
            drawings.Add(Fill("#B22234", $"M0,{top} h30 v1.538 h-30 Z"));
        }

        drawings.Add(Fill("#3C3B6E", "M0,0 H13 V10.77 H0 Z"));
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 5; column++)
            {
                var x = (1.5 + (column * 2.5)).ToString("0.###", CultureInfo.InvariantCulture);
                var y = (1.5 + (row * 2.6)).ToString("0.###", CultureInfo.InvariantCulture);
                drawings.Add(Fill("#FFFFFF", $"M{x},{y} l0.55,0.55 l-0.55,0.55 l-0.55,-0.55 Z"));
            }
        }

        return Flag([.. drawings]);
    }

    private static DrawingImage Portugal() => Flag(
        Fill("#DA291C", "M0,0 H30 V20 H0 Z"),
        Fill("#046A38", "M0,0 H12 V20 H0 Z"),
        Fill("#FFE900", "M7.5,10 A4.5,4.5 0 1 1 16.5,10 A4.5,4.5 0 1 1 7.5,10 Z"),
        Fill("#DA291C", "M9.8,7.6 H14.2 V10.8 C14.2,12.2 13.2,13 12,13 C10.8,13 9.8,12.2 9.8,10.8 Z"),
        Fill("#FFFFFF", "M10.8,8.6 H13.2 V10.8 C13.2,11.6 12.7,12 12,12 C11.3,12 10.8,11.6 10.8,10.8 Z"));

    private static DrawingImage Spain() => Flag(
        Fill("#AA151B", "M0,0 H30 V20 H0 Z"),
        Fill("#F1BF00", "M0,5 H30 V15 H0 Z"),
        Fill("#AA151B", "M7,7.5 H11 V11 C11,12.3 10,13 9,13 C8,13 7,12.3 7,11 Z"));

    private static DrawingImage Germany() => Flag(
        Fill("#000000", "M0,0 H30 V6.667 H0 Z"),
        Fill("#DD0000", "M0,6.667 H30 V13.333 H0 Z"),
        Fill("#FFCE00", "M0,13.333 H30 V20 H0 Z"));

    private static DrawingImage France() => Flag(
        Fill("#0055A4", "M0,0 H10 V20 H0 Z"),
        Fill("#FFFFFF", "M10,0 H20 V20 H10 Z"),
        Fill("#EF4135", "M20,0 H30 V20 H20 Z"));

    private static DrawingImage Globe()
    {
        var pen = new Pen(Brushes.Gray, 1.4);
        var drawings = new DrawingGroup();
        drawings.Children.Add(Fill("#00FFFFFF", "M0,0 H30 V20 H0 Z"));
        foreach (var data in new[]
        {
            "M6,10 A9,9 0 1 1 24,10 A9,9 0 1 1 6,10 Z",
            "M15,1 C9,6 9,14 15,19 C21,14 21,6 15,1",
            "M6,10 H24",
        })
        {
            drawings.Children.Add(new GeometryDrawing { Geometry = Geometry.Parse(data), Pen = pen });
        }

        return new DrawingImage(drawings);
    }

    private static GeometryDrawing Fill(string color, string data) =>
        new() { Brush = new SolidColorBrush(Color.Parse(color)), Geometry = Geometry.Parse(data) };

    // The border keeps a white area of a flag visible on a white list.
    private static DrawingImage Flag(params Drawing[] drawings)
    {
        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 30, 20)) };
        foreach (var drawing in drawings)
        {
            group.Children.Add(drawing);
        }

        group.Children.Add(new GeometryDrawing { Geometry = new RectangleGeometry(new Rect(0.25, 0.25, 29.5, 19.5)), Pen = new Pen(Brushes.Gray, 0.5) });
        return new DrawingImage(group);
    }
}
