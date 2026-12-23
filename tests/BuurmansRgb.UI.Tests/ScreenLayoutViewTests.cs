using System.Windows;
using System.Windows.Media;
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

    [Fact]
    public void Render_WhenMorePlacesThanColors_DrawsOpenCirclesAndARingAroundTheFirstLed() => Sta.Run(() =>
    {
        // Arrange
        var places = (ScreenLayout.Default with { Leds = new(1, 1, 1, 1) }).PlaceLeds(4);
        var view = new ScreenLayoutView
        {
            Places = places,
            Colors = [Red, RgbColor.Black, Blue],
            MonitorBrush = Brushes.DimGray,
            LineBrush = Brushes.Silver,
            FirstLedBrush = Brushes.White,
            OffBrush = Brushes.DarkSlateGray,
        };

        // Act
        view.Measure(new Size(480, 291));
        view.Arrange(new Rect(0, 0, 480, 291));
        var drawings = LedDrawings.Of(view);

        // Assert
        Assert.Equal(1 + 4 + 1, drawings.Count);
        Assert.Equal((Brushes.DimGray.Color, Brushes.Silver.Color), LookOf(drawings[0]));
        Assert.Equal((Color.FromRgb(255, 0, 0), null), LookOf(drawings[1]));
        Assert.Equal((Brushes.DarkSlateGray.Color, Brushes.Silver.Color), LookOf(drawings[2]));
        Assert.Equal((Color.FromRgb(0, 0, 255), null), LookOf(drawings[3]));
        Assert.Equal((null, Brushes.Silver.Color), LookOf(drawings[4]));

        var ring = drawings[5];
        Assert.Equal((null, Brushes.White.Color), LookOf(ring));
        Assert.Equal(CircleOf(drawings[1]).Center, CircleOf(ring).Center);
        Assert.True(CircleOf(ring).RadiusX > CircleOf(drawings[1]).RadiusX);
    });

    private static (Color? Fill, Color? Line) LookOf(GeometryDrawing drawing) =>
        ((drawing.Brush as SolidColorBrush)?.Color, (drawing.Pen?.Brush as SolidColorBrush)?.Color);

    private static EllipseGeometry CircleOf(GeometryDrawing drawing) => Assert.IsType<EllipseGeometry>(drawing.Geometry);
}
