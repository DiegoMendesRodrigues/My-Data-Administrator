using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MyDataAdministrator.Presentation.ViewModels.Workspaces;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>
/// The plan as boxes from the root down (ADR-MDA-066): each leaf takes a column and a parent sits over its children. A box
/// shows the step and its numbers, the costliest one has a heavier border, and a click selects it.
/// </summary>
public sealed class PlanGraphControl : Control
{
    /// <summary>Property of <see cref="Roots"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<PlanNodeViewModel>?> RootsProperty =
        AvaloniaProperty.Register<PlanGraphControl, IReadOnlyList<PlanNodeViewModel>?>(nameof(Roots));

    /// <summary>Property of <see cref="Selected"/>.</summary>
    public static readonly StyledProperty<PlanNodeViewModel?> SelectedProperty =
        AvaloniaProperty.Register<PlanGraphControl, PlanNodeViewModel?>(nameof(Selected), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private const double BoxWidth = 210;
    private const double BoxHeight = 46;
    private const double GapX = 14;
    private const double GapY = 30;
    private readonly List<(PlanNodeViewModel Step, Rect Box)> _boxes = [];
    private readonly List<(Point From, Point To)> _lines = [];

    static PlanGraphControl()
    {
        AffectsRender<PlanGraphControl>(SelectedProperty);
        AffectsMeasure<PlanGraphControl>(RootsProperty);
    }

    /// <summary>The roots of the plan.</summary>
    public IReadOnlyList<PlanNodeViewModel>? Roots
    {
        get => GetValue(RootsProperty);
        set => SetValue(RootsProperty, value);
    }

    /// <summary>The selected step.</summary>
    public PlanNodeViewModel? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Where each step was placed.</summary>
    internal IReadOnlyList<(PlanNodeViewModel Step, Rect Box)> Boxes => _boxes;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _boxes.Clear();
        _lines.Clear();
        var next = 0d;
        var depth = 0;
        foreach (var root in Roots ?? [])
        {
            Place(root, 0, ref next, ref depth);
        }

        return _boxes.Count == 0 ? default : new Size(next, ((depth + 1) * (BoxHeight + GapY)) - GapY + 8);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var ink = dark ? Brushes.White : Brushes.Black;
        var fill = new SolidColorBrush(dark ? Color.FromRgb(45, 45, 48) : Color.FromRgb(246, 246, 248));
        var costly = new SolidColorBrush(Color.FromArgb(70, 255, 185, 0));
        var line = new Pen(Brushes.Gray, 1);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        foreach (var (from, to) in _lines)
        {
            context.DrawLine(line, from, to);
        }

        foreach (var (step, box) in _boxes)
        {
            var border = ReferenceEquals(step, Selected) ? new Pen(new SolidColorBrush(Color.FromRgb(0, 120, 215)), 2.5) : new Pen(Brushes.Gray, step.IsCostliest ? 2 : 1);
            context.DrawRectangle(fill, border, box, 4, 4);
            if (step.IsCostliest)
            {
                context.DrawRectangle(costly, null, box, 4, 4);
            }

            Write(context, step.Title, box.TopLeft + new Point(8, 6), 12, ink);
            Write(context, step.Summary, box.TopLeft + new Point(8, 25), 11, Brushes.Gray);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetPosition(this);
        if (_boxes.FirstOrDefault(b => b.Box.Contains(point)).Step is { } step)
        {
            Selected = step;
            e.Handled = true;
        }
    }

    private static void Write(DrawingContext context, string text, Point at, double size, IBrush brush)
    {
        if (text.Length == 0)
        {
            return;
        }

        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush)
        {
            MaxTextWidth = BoxWidth - 16,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(formatted, at);
    }

    // Returns the middle of the box of the step.
    private double Place(PlanNodeViewModel step, int level, ref double next, ref int depth)
    {
        depth = Math.Max(depth, level);
        var top = level * (BoxHeight + GapY) + 2;
        var children = new List<double>(step.Children.Count);
        foreach (var child in step.Children)
        {
            children.Add(Place(child, level + 1, ref next, ref depth));
        }

        double middle;
        if (children.Count == 0)
        {
            middle = next + (BoxWidth / 2);
            next += BoxWidth + GapX;
        }
        else
        {
            middle = (children[0] + children[^1]) / 2;
        }

        _boxes.Add((step, new Rect(middle - (BoxWidth / 2), top, BoxWidth, BoxHeight)));
        foreach (var child in children)
        {
            _lines.Add((new Point(middle, top + BoxHeight), new Point(child, top + BoxHeight + GapY)));
        }

        return middle;
    }
}
