using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using MyDataAdministrator.Presentation.Resources;

namespace MyDataAdministrator.Presentation.Controls.Services;

/// <summary>The explanation at the top of an area: the icon of the area in a circle and one sentence per line.</summary>
public sealed partial class NoticeBox : Border
{
    /// <summary>Text of the notice; each sentence goes to its own line.</summary>
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Text));

    /// <summary>Name of the icon in <c>Assets/Icons.axaml</c>.</summary>
    public static readonly StyledProperty<string?> IconProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Icon));

    /// <summary>Color of the icon: the one the area has in the "Ferramentas" menu; blue when not given.</summary>
    public static readonly StyledProperty<IBrush?> IconBrushProperty = AvaloniaProperty.Register<NoticeBox, IBrush?>(nameof(IconBrush));

    /// <summary>Name of the area, shown when the box is minimized.</summary>
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<NoticeBox, string?>(nameof(Title));

    /// <summary>Whether only the icon and the name of the area show; the box starts like this.</summary>
    public static readonly StyledProperty<bool> IsMinimizedProperty = AvaloniaProperty.Register<NoticeBox, bool>(nameof(IsMinimized), true);

    private readonly Ellipse _ring = new() { StrokeThickness = 1.5 };
    private readonly StackPanel _lines = new() { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly PathIcon _icon = new();
    private readonly Panel _circle = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = new() { Name = "NoticeTitle", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly PathIcon _glyph = new() { Width = 12, Height = 12 };
    private readonly Button _toggle = new() { Name = "NoticeToggle", VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(8, 4) };

    /// <summary>Creates the box.</summary>
    public NoticeBox()
    {
        ApplyIconBrush();
        _circle.Children.Add(_ring);
        _circle.Children.Add(_icon);
        _title[!TextBlock.ForegroundProperty] = this.GetResourceObservable("AreaTitleBrush").ToBinding();
        _toggle.Content = _glyph;
        _toggle.Click += (_, _) => IsMinimized = !IsMinimized;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(_lines, 1);
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_toggle, 2);
        grid.Children.Add(_circle);
        grid.Children.Add(_lines);
        grid.Children.Add(_title);
        grid.Children.Add(_toggle);

        Child = grid;
        Margin = new Thickness(0, 10, 0, 8);
        BorderThickness = new Thickness(2);
        CornerRadius = new CornerRadius(4);
        this[!BorderBrushProperty] = this.GetResourceObservable("IconBlueBrush").ToBinding();
        ApplyState();
    }

    /// <summary>Name of the area.</summary>
    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Whether the explanation is hidden.</summary>
    public bool IsMinimized
    {
        get => GetValue(IsMinimizedProperty);
        set => SetValue(IsMinimizedProperty, value);
    }

    private void ApplyState()
    {
        var small = IsMinimized;
        _lines.IsVisible = !small;
        _title.IsVisible = small;
        _circle.Width = _circle.Height = small ? 28 : 46;
        _icon.Width = _icon.Height = small ? 16 : 28;
        _title.FontSize = TextElement.GetFontSize(this) + 4;
        Padding = small ? new Thickness(12, 4) : new Thickness(12, 10);
        var action = small ? Strings.PanelMaximize : Strings.PanelMinimize;
        _glyph[!PathIcon.DataProperty] = this.GetResourceObservable(small ? "IconRestore" : "IconMinimize").ToBinding();
        ToolTip.SetTip(_toggle, action);
        AutomationProperties.SetName(_toggle, action);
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

    /// <summary>Color of the icon and of its circle.</summary>
    public IBrush? IconBrush
    {
        get => GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
    }

    private void ApplyIconBrush()
    {
        if (IconBrush is { } brush)
        {
            _ring.Stroke = brush;
            _icon.Foreground = brush;
        }
        else
        {
            _ring[!Shape.StrokeProperty] = this.GetResourceObservable("IconBlueBrush").ToBinding();
            _icon[!PathIcon.ForegroundProperty] = this.GetResourceObservable("IconBlueBrush").ToBinding();
        }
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
        if (change.Property == IconBrushProperty)
        {
            ApplyIconBrush();
        }
        else if (change.Property == IsMinimizedProperty || change.Property == TextElement.FontSizeProperty)
        {
            ApplyState();
        }
        else if (change.Property == TitleProperty)
        {
            _title.Text = Title;
        }
        else if (change.Property == TextProperty)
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
        ApplyState();
        if (this.TryFindResource("Icon" + Icon, out var data))
        {
            _icon.Data = data as Geometry;
        }
    }
}
