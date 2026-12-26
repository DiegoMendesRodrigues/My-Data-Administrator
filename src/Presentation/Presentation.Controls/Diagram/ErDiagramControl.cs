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

    private readonly PanZoom _view = new(0.1, 3.0);
    private readonly Dictionary<(string Text, bool Bold), TextLayout> _texts = [];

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
        _view.Fit(Model is { } model ? new Rect(0, 0, model.Width, model.Height) : default, Bounds.Size, 1);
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
        else if (change.Property == BoundsProperty && _view.AutoFit)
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
        var area = new Rect(box.X, box.Y, box.Width, box.Height);
        if (!_view.Visible(Bounds.Size).Contains(area) && Bounds.Width > 0)
        {
            _view.CenterOn(area.Center, Bounds.Size);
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

        using (context.PushTransform(_view.Transform))
        {
            ErPainter.Paint(context, model, SelectedId, _view.Visible(Bounds.Size), withText: _view.Zoom >= 0.35, _texts);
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
        if (_view.Release() && Model is { } model)
        {
            SelectedId = ErPainter.HitTest(model, _view.ToWorld(e.GetPosition(this)))?.Id;
        }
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
}
