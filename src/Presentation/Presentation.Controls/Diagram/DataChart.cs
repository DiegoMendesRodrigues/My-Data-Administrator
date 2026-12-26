using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MyDataAdministrator.Presentation.ViewModels.Charts;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>Bars, lines, scatter or pie of a result (RF-MDA-037, ADR-MDA-075); the table below it says the same in words.</summary>
public sealed class DataChart : Control
{
    /// <summary>The chart to draw.</summary>
    public static readonly StyledProperty<ChartModel?> ModelProperty = AvaloniaProperty.Register<DataChart, ChartModel?>(nameof(Model));

    private int _hover = -1;

    static DataChart() => AffectsRender<DataChart>(ModelProperty);

    /// <summary>The chart to draw.</summary>
    public ChartModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>The chart as a PNG, black on white, with the painter the screen uses.</summary>
    public static byte[] RenderPng(ChartModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var size = new PixelSize(1200, 700);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            ChartPainter.Paint(context, model, new Size(size.Width, size.Height), new ChartColors(Brushes.Black, Brushes.White), -1);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Model is { } model)
        {
            var colors = new ChartColors(
                Brush("SystemControlForegroundBaseHighBrush", Brushes.Gray),
                Brush("SystemControlBackgroundAltHighBrush", Brushes.White));
            ChartPainter.Paint(context, model, Bounds.Size, colors, _hover);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        Hover(Model is { } model ? ChartPainter.Hit(model, Bounds.Size, e.GetPosition(this)) : -1);
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(-1);
    }

    private void Hover(int index)
    {
        if (index != _hover)
        {
            _hover = index;
            InvalidateVisual();
        }
    }

    private IBrush Brush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;
}
