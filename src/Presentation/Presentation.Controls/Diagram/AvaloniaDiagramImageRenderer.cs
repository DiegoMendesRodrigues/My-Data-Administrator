using Avalonia;
using Avalonia.Media.Imaging;
using MyDataAdministrator.Application.Abstractions.Schema;
using MyDataAdministrator.Presentation.ViewModels.Files;

namespace MyDataAdministrator.Presentation.Controls.Diagram;

/// <summary>Renders the ER diagram to PNG with the same painter the screen uses (ADR-MDA-005); a drawing too large for a bitmap is scaled down.</summary>
public sealed class AvaloniaDiagramImageRenderer : IDiagramImageRenderer
{
    private const double MaxSide = 16_000;

    /// <inheritdoc />
    public byte[] RenderPng(ErDiagramModel diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        var scale = Math.Min(1.0, MaxSide / Math.Max(1.0, Math.Max(diagram.Width, diagram.Height)));
        var size = new PixelSize((int)Math.Ceiling(Math.Max(1, diagram.Width * scale)), (int)Math.Ceiling(Math.Max(1, diagram.Height * scale)));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(Avalonia.Media.Brushes.White, new Rect(0, 0, size.Width, size.Height));
            using (context.PushTransform(Matrix.CreateScale(scale, scale)))
            {
                ErPainter.Paint(context, diagram, null, new Rect(0, 0, diagram.Width, diagram.Height), withText: true, []);
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }
}
