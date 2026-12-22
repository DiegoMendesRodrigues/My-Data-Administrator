using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The explanation at the top of an area: the icon of the area in a circle and one sentence per line.</summary>
public sealed partial class NoticeBox : Border
{
    /// <summary>Text of the notice; each sentence goes to its own line.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Text));

    /// <summary>Name of the icon in <c>Assets/Icons.axaml</c>.</summary>
    public static readonly StyledProperty<string?> IconProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Icon));

    private readonly StackPanel _lines = new() { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly PathIcon _icon = new() { Width = 18, Height = 18 };

    /// <summary>Creates the box.</summary>
    public NoticeBox()
    {
        var circle = new Panel { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Top };
        var ring = new Ellipse { StrokeThickness = 1.5 };
        ring[!Shape.StrokeProperty] = this.GetResourceObservable("IconBlueBrush").ToBinding();
        _icon[!PathIcon.ForegroundProperty] = this.GetResourceObservable("IconBlueBrush").ToBinding();
        circle.Children.Add(ring);
        circle.Children.Add(_icon);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        Grid.SetColumn(_lines, 1);
        grid.Children.Add(circle);
        grid.Children.Add(_lines);

        Child = grid;
        Padding = new Thickness(12, 10);
        Margin = new Thickness(0, 0, 0, 8);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(4);
        this[!BorderBrushProperty] = this.GetResourceObservable("SystemControlForegroundBaseLowBrush").ToBinding();
    }

    /// <summary>Text of the notice.</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Name of the icon.</summary>
    public string? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>One line per sentence.</summary>
    public static IReadOnlyList<string> Sentences(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : SentenceEnd().Split(text.Trim());

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            _lines.Children.Clear();
            foreach (var sentence in Sentences(Text))
            {
                _lines.Children.Add(new TextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap });
            }

            AutomationProperties.SetName(this, Text ?? string.Empty);
        }
        else if (change.Property == IconProperty && Avalonia.Application.Current?.TryGetResource("Icon" + Icon, ActualThemeVariant, out var data) == true)
        {
            _icon.Data = data as Geometry;
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.TryFindResource("Icon" + Icon, out var data))
        {
            _icon.Data = data as Geometry;
        }
    }
}
