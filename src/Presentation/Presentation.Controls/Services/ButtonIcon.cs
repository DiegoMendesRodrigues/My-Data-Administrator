using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// Puts an icon of <c>Assets/Icons.axaml</c> before the text of a button: <c>services:ButtonIcon.Name="Save"</c>. The content stays
/// the text, so bindings and the accessible name do not change.
/// </summary>
public sealed class ButtonIcon : AvaloniaObject
{
    /// <summary>Name of the icon, without the <c>Icon</c> prefix.</summary>
    public static readonly AttachedProperty<string?> NameProperty =
        AvaloniaProperty.RegisterAttached<ButtonIcon, Button, string?>("Name");

    static ButtonIcon() => NameProperty.Changed.AddClassHandler<Button>((button, _) =>
        button.ContentTemplate = GetName(button) is { } name ? Template(button, name) : null);

    /// <summary>Sets the icon.</summary>
    public static void SetName(Button button, string? value)
    {
        ArgumentNullException.ThrowIfNull(button);
        button.SetValue(NameProperty, value);
    }

    /// <summary>The icon.</summary>
    public static string? GetName(Button button)
    {
        ArgumentNullException.ThrowIfNull(button);
        return button.GetValue(NameProperty);
    }

    private static FuncDataTemplate<object?> Template(Button button, string name) => new((content, _) =>
    {
        var icon = new PathIcon { Width = 14, Height = 14 };
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable("Icon" + name, value => value as Geometry));

        // On the accent button the icon keeps the color of the text.
        if (!button.Classes.Contains("accent"))
        {
            var brush = name is "Delete" or "PlugOff" ? "IconRedBrush" : "IconBlueBrush";
            icon.Bind(PathIcon.ForegroundProperty, icon.GetResourceObservable(brush, value => value as IBrush));
        }

        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(icon);
        panel.Children.Add(new TextBlock { Text = content?.ToString(), VerticalAlignment = VerticalAlignment.Center });
        return panel;
    });
}
