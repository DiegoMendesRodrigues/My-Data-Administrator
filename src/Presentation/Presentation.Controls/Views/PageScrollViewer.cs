using Avalonia;
using Avalonia.Controls;

namespace MyDataAdministrator.Presentation.Controls.Views;

/// <summary>
/// Vertical scroll bar for a page whose content fills the window (grids, trees, diagrams): the content gets the height of the view,
/// and never less than <see cref="ContentMinHeight"/>, below which the page scrolls instead of squeezing.
/// </summary>
public sealed class PageScrollViewer : ScrollViewer
{
    /// <summary>Smallest height the content is laid out with.</summary>
    public double ContentMinHeight { get; set; } = 640;

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Content is Control content && double.IsFinite(availableSize.Height))
        {
            content.Height = Math.Max(availableSize.Height - content.Margin.Top - content.Margin.Bottom, ContentMinHeight);
        }

        return base.MeasureOverride(availableSize);
    }
}
