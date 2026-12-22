using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Turns an icon name of the view models into its drawing in <c>Assets/Icons.axaml</c>.</summary>
public sealed class IconConverter : IValueConverter
{
    /// <summary>The shared instance.</summary>
    public static IconConverter Instance { get; } = new();

    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string name && Avalonia.Application.Current is { } app && app.TryGetResource("Icon" + name, app.ActualThemeVariant, out var found)
            ? found as Geometry
            : null;

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
