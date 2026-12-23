namespace BuurmansRgb.Core.Tests;

public sealed class ScreenLayoutPlacesTests
{
    [Fact]
    public void PlaceLeds_WhenTheSidesHaveLeds_FollowsTheStrip()
    {
        var layout = new ScreenLayout { Leds = new(Top: 2, Right: 1, Bottom: 0, Left: 1), StartCorner = ScreenCorner.BottomLeft };

        var places = layout.PlaceLeds(ledCount: 4);

        Assert.Equal([new(ScreenSide.Left, 0, 1), new(ScreenSide.Top, 0, 0.5), new(ScreenSide.Top, 0.5, 1), new(ScreenSide.Right, 0, 1)], places);
    }

    [Fact]
    public void PlaceLeds_WhenTheBottomHasAGap_LeavesTheMiddleFree()
    {
        var layout = new ScreenLayout { Leds = new(0, 0, Bottom: 2, 0), BottomGap = 2 };

        var places = layout.PlaceLeds(ledCount: 2);

        Assert.Equal([new(ScreenSide.Bottom, 0, 0.25), new(ScreenSide.Bottom, 0.75, 1)], places);
    }

    [Fact]
    public void PlaceLeds_WithoutCounts_PlacesEveryLed() =>
        Assert.Equal(101, ScreenLayout.Default.PlaceLeds(ledCount: 101).Count);
}
