using Avalonia;
using Avalonia.Input;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>
/// Pan and zoom of a drawing over a world in its own units (component C6 of the Phase 11 plan): the ER diagram, the picture of the
/// value panel and the map use the same wheel, drag and keys.
/// </summary>
internal sealed class PanZoom(double minZoom, double maxZoom)
{
    private const double KeyStep = 48;
    private const double Factor = 1.15;
    private Point? _dragFrom;
    private bool _dragged;

    public double Zoom { get; private set; } = 1;

    public Vector Offset { get; private set; }

    /// <summary>Whether the drawing keeps fitting the viewport; it stops at the first zoom or drag.</summary>
    public bool AutoFit { get; private set; } = true;

    public Matrix Transform => Matrix.CreateScale(Zoom, Zoom) * Matrix.CreateTranslation(Offset.X, Offset.Y);

    public Rect Visible(Size viewport) => new(-Offset.X / Zoom, -Offset.Y / Zoom, viewport.Width / Zoom, viewport.Height / Zoom);

    public Point ToWorld(Point screen) => new((screen.X - Offset.X) / Zoom, (screen.Y - Offset.Y) / Zoom);

    public Point ToScreen(Point world) => new(world.X * Zoom + Offset.X, world.Y * Zoom + Offset.Y);

    /// <summary>Scales and centres <paramref name="world"/> so all of it shows, up to <paramref name="maxFit"/>.</summary>
    public void Fit(Rect world, Size viewport, double maxFit)
    {
        AutoFit = true;
        if (world.Width <= 0 || world.Height <= 0 || viewport.Width <= 0 || viewport.Height <= 0)
        {
            return;
        }

        Zoom = Math.Min(maxFit, Math.Min(viewport.Width / world.Width, viewport.Height / world.Height));
        Offset = new Vector(viewport.Width / 2 - world.Center.X * Zoom, viewport.Height / 2 - world.Center.Y * Zoom);
    }

    public void ZoomAt(Point anchor, double factor)
    {
        AutoFit = false;
        var next = Math.Clamp(Zoom * factor, Math.Min(minZoom, Zoom), Math.Max(maxZoom, Zoom));
        var world = ToWorld(anchor);
        Zoom = next;
        Offset = new Vector(anchor.X - world.X * Zoom, anchor.Y - world.Y * Zoom);
    }

    /// <summary>Puts <paramref name="world"/> in the middle without changing the zoom.</summary>
    public void CenterOn(Point world, Size viewport) =>
        Offset = new Vector(viewport.Width / 2 - world.X * Zoom, viewport.Height / 2 - world.Y * Zoom);

    public void Wheel(Point anchor, double delta) => ZoomAt(anchor, delta > 0 ? Factor : 1 / Factor);

    public void Press(Point at)
    {
        _dragFrom = at;
        _dragged = false;
    }

    /// <summary>Pans while the button is down; returns whether the drawing moved.</summary>
    public bool Move(Point now)
    {
        if (_dragFrom is not { } from || (!_dragged && Math.Abs(now.X - from.X) + Math.Abs(now.Y - from.Y) < 4))
        {
            return false;
        }

        _dragged = true;
        AutoFit = false;
        Offset += now - from;
        _dragFrom = now;
        return true;
    }

    /// <summary>Ends the gesture; returns whether it was a click and not a drag.</summary>
    public bool Release()
    {
        var click = _dragFrom is not null && !_dragged;
        _dragFrom = null;
        return click;
    }

    /// <summary>+, - and the arrows; <c>false</c> for other keys. The key 0 is left to the owner, which knows what to fit.</summary>
    public bool Press(Key key, Size viewport)
    {
        var center = new Point(viewport.Width / 2, viewport.Height / 2);
        switch (key)
        {
            case Key.Add or Key.OemPlus:
                ZoomAt(center, Factor);
                return true;
            case Key.Subtract or Key.OemMinus:
                ZoomAt(center, 1 / Factor);
                return true;
            case Key.Left:
                return Pan(new Vector(KeyStep, 0));
            case Key.Right:
                return Pan(new Vector(-KeyStep, 0));
            case Key.Up:
                return Pan(new Vector(0, KeyStep));
            case Key.Down:
                return Pan(new Vector(0, -KeyStep));
            default:
                return false;
        }
    }

    private bool Pan(Vector delta)
    {
        AutoFit = false;
        Offset += delta;
        return true;
    }
}
