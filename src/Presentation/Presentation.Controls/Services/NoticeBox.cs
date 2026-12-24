using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>
/// The header of a page: a blue band with the icon and the name of the area in white, and a help button that opens the
/// explanation, one sentence per line.
/// </summary>
public sealed partial class NoticeBox : Border
{
    /// <summary>Height of the band.</summary>
    public const double BandHeight = 60;

    /// <summary>Space between the band and the content of the page.</summary>
    public const double SpaceBelow = 20;

    /// <summary>How far the band goes past the margins of the page, so that it spans the whole area.</summary>
    public const double PageMargin = 14;

    /// <summary>Explanation of the area, shown by the help button.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Text));

    /// <summary>Name of the icon in <c>Assets/Icons.axaml</c>.</summary>
    public static readonly StyledProperty<string?> IconProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Icon));

    /// <summary>Name of the area.</summary>
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Title));

    private readonly PathIcon _icon = new() { Width = 22, Height = 22, Foreground = Brushes.White };
    private readonly StackPanel _lines = new() { Spacing = 4, MaxWidth = 400 };
    private readonly TextBlock _title = new()
    {
        Name = "NoticeTitle",
        FontSize = 20,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brushes.White,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private readonly Button _help = new()
    {
        Name = "NoticeHelp",
        Width = 36,
        Height = 36,
        Padding = new Thickness(0),
        Background = Brushes.Transparent,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Creates the header.</summary>
    public NoticeBox()
    {
        var circle = new Panel { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Center };
        circle.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 2 });
        circle.Children.Add(_icon);

        var glyph = new PathIcon { Width = 26, Height = 26, Foreground = Brushes.White };
        glyph[!PathIcon.DataProperty] = this.GetResourceObservable("IconHelp").ToBinding();
        _help.Content = glyph;
        _help.Flyout = new Flyout { Content = _lines, Placement = PlacementMode.BottomEdgeAlignedRight };

        // The theme would paint the button light on hover, and the white icon would vanish into it.
        var hover = new SolidColorBrush(Colors.White, 0.25);
        _help.Resources["ButtonBackgroundPointerOver"] = hover;
        _help.Resources["ButtonBackgroundPressed"] = hover;
        ToolTip.SetTip(_help, Strings.MenuHelp);
        AutomationProperties.SetName(_help, Strings.MenuHelp);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 18 };
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_help, 2);
        grid.Children.Add(circle);
        grid.Children.Add(_title);
        grid.Children.Add(_help);

        Child = grid;
        Height = BandHeight;
        Padding = new Thickness(28, 0, 28, 0);
        Background = new SolidColorBrush(Color.Parse("#92BBDA"));
        BorderBrush = new SolidColorBrush(Color.Parse("#1F6FB2"));
        BorderThickness = new Thickness(0, 0, 0, 3);
        Margin = new Thickness(-PageMargin, 0, -PageMargin, SpaceBelow);
    }

    /// <summary>Name of the area.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Explanation of the area.</summary>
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
        if (change.Property == TitleProperty)
        {
            _title.Text = Title;
            AutomationProperties.SetName(this, Title ?? string.Empty);
        }
        else if (change.Property == TextProperty)
        {
            _lines.Children.Clear();
            foreach (var sentence in Sentences(Text))
            {
                _lines.Children.Add(new TextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap });
            }

            AutomationProperties.SetHelpText(this, Text ?? string.Empty);
        }
        else if (change.Property == IconProperty)
        {
            ApplyIcon();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The panel already puts its own spacing below the band.
        var spacing = Parent is StackPanel panel ? panel.Spacing : 0;
        Margin = new Thickness(-PageMargin, 0, -PageMargin, SpaceBelow - spacing);
        ApplyIcon();
    }

    private void ApplyIcon()
    {
        if (this.TryFindResource("Icon" + Icon, out var data))
        {
            _icon.Data = data as Geometry;
        }
    }
}
