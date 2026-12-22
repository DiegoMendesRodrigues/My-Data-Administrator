using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>Turns key presses into the text the shortcuts are kept in (<c>Ctrl+Alt+Shift+Key</c>) and back into menu gestures.</summary>
public static class ShortcutGestures
{
    /// <summary>For <c>MenuItem.InputGesture</c>, which only shows the keys.</summary>
    public static IValueConverter ToKeyGesture { get; } = new GestureConverter();

    /// <summary>The text of a key press, or <c>null</c> for a modifier alone.</summary>
    public static string? FromKey(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System)
        {
            return null;
        }

        // Some keys have two names in the enumeration.
        var key = e.Key switch
        {
            Key.Enter => "Enter",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            _ => e.Key.ToString(),
        };
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : string.Empty;
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : string.Empty;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : string.Empty;
        return ctrl + alt + shift + key;
    }

    private sealed class GestureConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not string text)
            {
                return null;
            }

            try
            {
                return KeyGesture.Parse(text);
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
