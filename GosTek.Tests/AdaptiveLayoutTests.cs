using GosTek.Views;
using GosTek.Platforms.Windows;

namespace GosTek.Tests;

public class AdaptiveLayoutTests
{
    [Theory]
    [InlineData(800, 176)]
    [InlineData(999, 176)]
    [InlineData(1000, 214)]
    [InlineData(1366, 214)]
    public void DragAreaStartsAfterRailAtEachScale(int width, int expected)
    {
        var rail = AppTabBar.WindowsRailWidthFor(width);
        Assert.Equal(expected, rail);
        foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
        {
            int pixels = (int)Math.Round(width * scale);
            var area = WindowSizing.CalculateDragRect(pixels, scale, rail, rightInsetPixels: 140);
            Assert.Equal((int)Math.Round(expected * scale), area.X);
            Assert.Equal(pixels - 140, area.X + area.Width);
            Assert.True(area.Width > 0);
        }
    }

    [Theory]
    [InlineData(220, true, 220)]
    [InlineData(390, true, 360)]
    [InlineData(640, true, 480)]
    [InlineData(1024, true, 520)]
    [InlineData(520, false, 496)]
    [InlineData(720, false, 560)]
    public void CompactChatFitsAvailableHeight(double height, bool android, double expected)
        => Assert.Equal(expected, FieldsPage.CompactChatHeight(height, android));
}
