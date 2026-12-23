using BuurmansRgb.Core;

namespace BuurmansRgb.Effects.Tests;

// The image is 10 by 10 with a depth of one pixel. Red tells the column and green the row, times
// ten, so a color tells where an LED looks.
public sealed class ScreenMapperTests
{
    private static readonly RgbColor TopFirst = At(2, 0);
    private static readonly RgbColor TopLast = At(7, 0);
    private static readonly RgbColor RightFirst = At(9, 2);
    private static readonly RgbColor RightLast = At(9, 7);
    private static readonly RgbColor BottomFirst = At(7, 9);
    private static readonly RgbColor BottomLast = At(2, 9);
    private static readonly RgbColor LeftFirst = At(0, 7);
    private static readonly RgbColor LeftLast = At(0, 2);

    private static readonly RgbColor[] Around =
        [TopFirst, TopLast, RightFirst, RightLast, BottomFirst, BottomLast, LeftFirst, LeftLast];

    [Theory]
    [InlineData(ScreenCorner.TopLeft, 0)]
    [InlineData(ScreenCorner.TopRight, 2)]
    [InlineData(ScreenCorner.BottomRight, 4)]
    [InlineData(ScreenCorner.BottomLeft, 6)]
    public void Map_WhenClockwise_StartsAtTheCorner(ScreenCorner corner, int firstPlace)
    {
        var layout = new ScreenLayout { Leds = new(2, 2, 2, 2), StartCorner = corner };

        AssertPlaces([.. Around[firstPlace..], .. Around[..firstPlace]], Map(layout, 8));
    }

    [Theory]
    [InlineData(ScreenCorner.TopLeft, 0)]
    [InlineData(ScreenCorner.TopRight, 2)]
    [InlineData(ScreenCorner.BottomRight, 4)]
    [InlineData(ScreenCorner.BottomLeft, 6)]
    public void Map_WhenCounterclockwise_StartsAtTheCornerTheOtherWayAround(ScreenCorner corner, int firstPlace)
    {
        var layout = new ScreenLayout { Leds = new(2, 2, 2, 2), StartCorner = corner, IsClockwise = false };
        RgbColor[] clockwise = [.. Around[firstPlace..], .. Around[..firstPlace]];

        AssertPlaces([.. clockwise.Reverse()], Map(layout, 8));
    }

    [Fact]
    public void Map_WhenTheSidesDiffer_DividesEachSideByItsOwnCount()
    {
        var layout = new ScreenLayout { Leds = new(Top: 5, Right: 1, Bottom: 0, Left: 0), StartCorner = ScreenCorner.TopLeft };

        AssertPlaces([At(0, 0), At(2, 0), At(4, 0), At(6, 0), At(8, 0), At(9, 5)], Map(layout, 6), tolerance: 12);
    }

    [Fact]
    public void Map_WhenTheBottomHasAGap_SkipsTheMiddle()
    {
        var layout = new ScreenLayout { Leds = new(0, 0, Bottom: 4, 0), BottomGap = 6, StartCorner = ScreenCorner.BottomRight };

        AssertPlaces([At(9, 9), At(8, 9), At(1, 9), At(0, 9)], Map(layout, 4), tolerance: 0);
    }

    [Fact]
    public void Map_WhenTheDeviceHasMoreLedsThanTheLayout_LeavesTheRestBlack()
    {
        var layout = new ScreenLayout { Leds = new(2, 0, 0, 0), StartCorner = ScreenCorner.TopLeft };

        var leds = Map(layout, 4);

        Assert.Equal([RgbColor.Black, RgbColor.Black], leds[2..]);
        Assert.NotEqual(RgbColor.Black, leds[1]);
    }

    [Fact]
    public void Map_WhenTheDeviceHasFewerLedsThanTheLayout_ShowsTheFirst()
    {
        var layout = new ScreenLayout { Leds = new(2, 2, 2, 2), StartCorner = ScreenCorner.TopLeft };

        AssertPlaces(Around[..3], Map(layout, 3));
    }

    [Fact]
    public void Map_WhenThereAreMoreLedsThanPixels_GivesEveryLedAPixel()
    {
        var layout = new ScreenLayout { Leds = new(Top: 100, 0, 0, 0), StartCorner = ScreenCorner.TopLeft };

        var leds = Map(layout, 100);

        AssertPlaces([At(0, 0)], leds[..1], tolerance: 0);
        AssertPlaces([At(9, 0)], leds[^1..], tolerance: 0);
    }

    [Fact]
    public void Map_WhenHalfOfTheAreaIsWhite_AveragesLightAndNotTheChannelValues()
    {
        // Arrange
        var layout = new ScreenLayout { Leds = new(Top: 1, 0, 0, 0) };
        var frame = CreateFrame(2, 2, (x, _) => x == 0 ? RgbColor.White : RgbColor.Black);
        var leds = new RgbColor[1];

        // Act
        new ScreenMapper(layout, 1).Map(frame, leds);

        // Assert
        Assert.Equal(new RgbColor(188, 188, 188), leds[0]);
    }

    [Fact]
    public void Map_WhenTheDepthGrows_LooksFurtherFromTheEdge()
    {
        // Arrange
        var frame = CreateFrame(10, 10, (_, y) => y == 0 ? RgbColor.Black : Red);
        var leds = new RgbColor[1];
        var shallow = new ScreenLayout { Leds = new(Top: 1, 0, 0, 0), Depth = 10 };

        // Act
        new ScreenMapper(shallow, 1).Map(frame, leds);
        var atTheEdge = leds[0];
        new ScreenMapper(shallow with { Depth = 50 }, 1).Map(frame, leds);

        // Assert
        Assert.Equal(RgbColor.Black, atTheEdge);
        Assert.True(leds[0].R > 200);
    }

    [Fact]
    public void Map_WhenTheImageGetsAnotherSize_LooksAtTheSamePlace()
    {
        // Arrange
        var layout = new ScreenLayout { Leds = new(0, Right: 1, 0, 0) };
        var mapper = new ScreenMapper(layout, 1);
        var leds = new RgbColor[1];
        mapper.Map(CreateFrame(10, 10, (x, _) => x == 9 ? Red : Blue), leds);

        // Act
        mapper.Map(CreateFrame(40, 20, (x, _) => x >= 36 ? Green : Blue), leds);

        // Assert
        Assert.Equal(Green, leds[0]);
    }

    private static RgbColor At(int x, int y) => new((byte)(x * 10), (byte)(y * 10), 0);

    private static RgbColor[] Map(ScreenLayout layout, int ledCount)
    {
        var leds = new RgbColor[ledCount];
        new ScreenMapper(layout, ledCount).Map(CreateFrame(10, 10, At), leds);
        return leds;
    }

    private static ScreenFrame CreateFrame(int width, int height, Func<int, int, RgbColor> pixel)
    {
        var frame = new ScreenFrame();
        var pixels = frame.Resize(width, height, timestamp: 1);
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = pixel(index % width, index / width);
        }

        return frame;
    }

    private static void AssertPlaces(RgbColor[] expected, RgbColor[] actual, int tolerance = 10)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var led = 0; led < expected.Length; led++)
        {
            Assert.InRange(actual[led].R, expected[led].R - tolerance, expected[led].R + tolerance);
            Assert.InRange(actual[led].G, expected[led].G - tolerance, expected[led].G + tolerance);
        }
    }
}
