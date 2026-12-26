using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>
/// Draws the picture of the value panel with fit, zoom and pan (ADR-MDA-078). The bytes are not trusted: the caller only gives
/// those whose header passed the size limits, the decoder runs on the thread pool and its failure becomes <see cref="Failed"/>.
/// </summary>
public sealed class ImagePreview : Control
{
    /// <summary>Bytes of the picture.</summary>
    public static readonly StyledProperty<byte[]?> DataProperty = AvaloniaProperty.Register<ImagePreview, byte[]?>(nameof(Data));

    private readonly PanZoom _view = new(0.05, 16);
    private Bitmap? _bitmap;
    private int _version;

    static ImagePreview()
    {
        AffectsRender<ImagePreview>(DataProperty);
        FocusableProperty.OverrideDefaultValue<ImagePreview>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ImagePreview>(true);
    }

    /// <summary>Raised when the decoder refuses the bytes.</summary>
    public event EventHandler? Failed;

    /// <summary>Bytes of the picture.</summary>
    public byte[]? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>The decoding of the current bytes; tests wait on it.</summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>Whether a picture is drawn.</summary>
    public bool HasPicture => _bitmap is not null;

    /// <summary>Makes the whole picture visible.</summary>
    public void FitToView()
    {
        _view.Fit(_bitmap is { } bitmap ? new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height) : default, Bounds.Size, 1);
        InvalidateVisual();
    }

    /// <summary>Zooms around the centre.</summary>
    public void Zoom(double factor)
    {
        _view.ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), factor);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DataProperty)
        {
            Loading = LoadAsync(change.GetNewValue<byte[]?>());
        }
        else if (change.Property == BoundsProperty && _view.AutoFit)
        {
            FitToView();
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_bitmap is not { } bitmap)
        {
            return;
        }

        using (context.PushTransform(_view.Transform))
        {
            context.DrawImage(bitmap, new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height));
        }
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _view.Wheel(e.GetPosition(this), e.Delta.Y);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _view.Press(e.GetPosition(this));
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_view.Move(e.GetPosition(this)))
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _view.Release();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.D0 or Key.NumPad0)
        {
            FitToView();
        }
        else if (_view.Press(e.Key, Bounds.Size))
        {
            InvalidateVisual();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private async Task LoadAsync(byte[]? data)
    {
        var version = ++_version;
        Replace(null);
        if (data is null)
        {
            return;
        }

        Bitmap? decoded;
        try
        {
            decoded = await Task.Run(() =>
            {
                using var stream = new MemoryStream(data, writable: false);
                return new Bitmap(stream);
            });
        }
#pragma warning disable CA1031 // The native decoder reports bad content with exceptions of several types; none may end the application.
        catch (Exception)
#pragma warning restore CA1031
        {
            if (version == _version)
            {
                Failed?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        if (version != _version)
        {
            decoded.Dispose();
            return;
        }

        Replace(decoded);
        FitToView();
    }

    private void Replace(Bitmap? bitmap)
    {
        var old = _bitmap;
        _bitmap = bitmap;
        old?.Dispose();
        InvalidateVisual();
    }
}
