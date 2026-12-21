using MyDataAdministrator.Presentation.Controls.Views;

namespace MyDataAdministrator.UI.Smoke;

public sealed class WindowFitTests
{
    [Fact]
    public void At150Percent_On1080p_TheWindowShrinksToTheUsableArea()
    {
        // 1920x1040 usable pixels (taskbar excluded) at 150% = 1280x693 units.
        var (width, height) = WindowFit.Fit(1100, 720, 1920, 1040, 1.5);

        Assert.Equal(1100, width);
        Assert.True(height <= 1040 / 1.5);
        Assert.Equal(658, height);
    }

    [Fact]
    public void WhenItFits_TheWantedSizeIsKept()
    {
        Assert.Equal((1100d, 720d), WindowFit.Fit(1100, 720, 2560, 1400, 1));
    }

    [Fact]
    public void InvalidScaling_IsTreatedAsOne()
    {
        Assert.Equal((1100d, 720d), WindowFit.Fit(1100, 720, 2560, 1400, 0));
    }
}
