using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using MyDataAdministrator.Application.Abstractions.Schema;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>
/// Draws the ER diagram in Crow's Foot notation (RF-MDA-040, ADR-MDA-005) with pan (drag or arrows), zoom (wheel or +/-) and
/// selection (click), and keeps <see cref="SelectedId"/> in step with the structure tree. The tree remains the accessible way to
/// read the same model.
/// </summary>
public sealed class ErDiagramControl : Control
{
    /// <summary>The laid-out diagram.</summary>
    public static readonly StyledProperty<ErDiagramModel?> ModelProperty =
        AvaloniaProperty.Register<ErDiagramControl, ErDiagramModel?>(nameof(Model));

    /// <summary>Key of the selected table.</summary>
    public static readonly StyledProperty<string?> SelectedIdProperty =
        AvaloniaProperty.Register<ErDiagramControl, string?>(nameof(SelectedId), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private const double MinZoom = 0.1;
    private const double MaxZoom = 3.0;
    private double _zoom = 1;
    private Vector _offset;
    private readonly Dictionary<(string Text, bool Bold), TextLayout> _texts = [];
    private Point? _dragFrom;
    private bool _dragged;
    private bool _autoFit = true;

    static ErDiagramControl()
    {
        AffectsRender<ErDiagramControl>(ModelProperty, SelectedIdProperty);
        FocusableProperty.OverrideDefaultValue<ErDiagramControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ErDiagramControl>(true);
    }

    /// <summary>The laid-out diagram.</summary>
    public ErDiagramModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>Key of the selected table.</summary>
    public string? SelectedId
    {
        get => GetValue(SelectedIdProperty);
        set => SetValue(SelectedIdProperty, value);
    }

    /// <summary>Scales and centres the diagram so every table shows; it keeps fitting until the user zooms or drags.</summary>
    public void FitToView()
    {
        _autoFit = true;
        if (Model is not { Width: > 0, Height: > 0 } model || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        _zoom = Math.Min(1, Math.Min(Bounds.Width / model.Width, Bounds.Height / model.Height));
        _offset = new Vector((Bounds.Width - model.Width * _zoom) / 2, (Bounds.Height - model.Height * _zoom) / 2);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty)
        {
            _texts.Clear();
            FitToView();
        }
        else if (change.Property == BoundsProperty && _autoFit)
        {
            FitToView();
        }
        else if (change.Property == SelectedIdProperty && Model is { } model && model.Boxes.FirstOrDefault(b => b.Id == SelectedId) is { } box)
        {
            Reveal(box);
        }
    }

    private void Reveal(ErBox box)
    {
        var view = new Rect(-_offset.X / _zoom, -_offset.Y / _zoom, Bounds.Width / _zoom, Bounds.Height / _zoom);
        if (!view.Contains(new Rect(box.X, box.Y, box.Width, box.Height)) && Bounds.Width > 0)
        {
            _offset = new Vector(-(box.X + box.Width / 2) * _zoom + Bounds.Width / 2, -(box.Y + box.Height / 2) * _zoom + Bounds.Height / 2);
        }
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.White, new Rect(Bounds.Size));
        if (Model is not { } model)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_offset.X, _offset.Y)))
        {
            var visible = new Rect(-_offset.X / _zoom, -_offset.Y / _zoom, Bounds.Width / _zoom, Bounds.Height / _zoom);
            ErPainter.Paint(context, model, SelectedId, visible, withText: _zoom >= 0.35, _texts);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var anchor = e.GetPosition(this);
        ZoomAt(anchor, e.Delta.Y > 0 ? 1.15 : 1 / 1.15);
        e.Handled = true;
    }

    private void ZoomAt(Point anchor, double factor)
    {
        _autoFit = false;
        var next = Math.Clamp(_zoom * factor, Math.Min(MinZoom, _zoom), MaxZoom);
        var diagram = new Point((anchor.X - _offset.X) / _zoom, (anchor.Y - _offset.Y) / _zoom);
        _zoom = next;
        _offset = new Vector(anchor.X - diagram.X * _zoom, anchor.Y - diagram.Y * _zoom);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        _dragFrom = e.GetPosition(this);
        _dragged = false;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from)
        {
            return;
        }

        var now = e.GetPosition(this);
        if (!_dragged && Math.Abs(now.X - from.X) + Math.Abs(now.Y - from.Y) < 4)
        {
            return;
        }

        _dragged = true;
        _autoFit = false;
        _offset += now - from;
        _dragFrom = now;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragged && Model is { } model)
        {
            var at = e.GetPosition(this);
            var hit = ErPainter.HitTest(model, new Point((at.X - _offset.X) / _zoom, (at.Y - _offset.Y) / _zoom));
            SelectedId = hit?.Id;
        }

        _dragFrom = null;
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = 48.0;
        _autoFit &= e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down);
        switch (e.Key)
        {
            case Key.Add or Key.OemPlus:
                ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), 1.15);
                break;
            case Key.Subtract or Key.OemMinus:
                ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), 1 / 1.15);
                break;
            case Key.D0 or Key.NumPad0:
                FitToView();
                break;
            case Key.Left:
                _offset += new Vector(step, 0);
                InvalidateVisual();
                break;
            case Key.Right:
                _offset -= new Vector(step, 0);
                InvalidateVisual();
                break;
            case Key.Up:
                _offset += new Vector(0, step);
                InvalidateVisual();
                break;
            case Key.Down:
                _offset -= new Vector(0, step);
                InvalidateVisual();
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
