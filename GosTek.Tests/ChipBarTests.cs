using GosTek.Controls;

namespace GosTek.Tests;

public class ChipBarTests
{
    [Theory]
    [InlineData(0, 1, 64)]
    [InlineData(64, 1, 160)]
    [InlineData(160, 1, 210)]
    [InlineData(210, -1, 160)]
    [InlineData(65, -1, 0)]
    [InlineData(0, -1, 0)]
    public void ArrowsAlignVariableWidthChips(double offset, int direction, double expected)
    {
        Assert.Equal(expected, ChipBar.NextOffset([0, 72, 168, 302], offset, 210, direction));
    }

    [Fact]
    public void RowThatFitsDoesNotScroll()
    {
        Assert.Equal(0, ChipBar.NextOffset([0, 72], 0, -40, 1));
    }
}
