using System.Windows;
using BuurmansRgb.Core;
using BuurmansRgb.UI.Views;

namespace BuurmansRgb.UI.Tests;

public sealed class ScreenLayoutViewTests
{
    private static readonly Rect Line = new(10, 20, 400, 200);

    // Along a side a place goes clockwise, as the LEDs do.
    [Theory]
    [InlineData(ScreenSide.Top, 110, 20)]
    [InlineData(ScreenSide.Right, 410, 70)]
    [InlineData(ScreenSide.Bottom, 310, 220)]
    [InlineData(ScreenSide.Left, 10, 170)]
    public void CenterOf_WhenAQuarterAlongASide_IsAQuarterClockwise(ScreenSide side, double x, double y)
    {
        var center = ScreenLayoutView.CenterOf(new ScreenLedPlace(side, 0.2, 0.3), Line);

        Assert.Equal(x, center.X, 3);
        Assert.Equal(y, center.Y, 3);
    }

    [Theory]
    [InlineData(4, ScreenLayoutView.MaxDiameter)]
    [InlineData(100, 1.6 * 2)]
    [InlineData(1000, ScreenLayoutView.MinDiameter)]
    public void DiameterOf_WhenTheSideGetsFuller_ShrinksUpToTheSmallest(int ledsOnTop, double expected)
    {
        var places = (ScreenLayout.Default with { Leds = new(ledsOnTop, 0, 0, 0) }).PlaceLeds(ledsOnTop);

        Assert.Equal(expected, ScreenLayoutView.DiameterOf(places, Line), 3);
    }

    [Fact]
    public void Measure_WhenThereIsMoreRoom_KeepsTheShapeOfAMonitor() => Sta.Run(() =>
    {
        var view = new ScreenLayoutView();

        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.Equal(480, view.DesiredSize.Width);
        Assert.Equal(291, view.DesiredSize.Height);
    });
}
