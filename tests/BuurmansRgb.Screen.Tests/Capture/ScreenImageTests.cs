using BuurmansRgb.Capture.Frames;
using BuurmansRgb.Capture.Monitors;
using BuurmansRgb.Core;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class ScreenImageTests
{
    private const int Width = 3;
    private const int Height = 2;
    private const int Stride = 16;
    private static readonly RgbColor TopLeft = new(1, 2, 3);

    [Theory]
    [InlineData(0, 3, 2, 0, 0)]
    [InlineData(1, 2, 3, 1, 0)]
    [InlineData(2, 3, 2, 2, 1)]
    [InlineData(3, 2, 3, 0, 2)]
    public void CopyTo_WhenMonitorIsRotated_TurnsTheImage(int quarterTurns, int width, int height, int x, int y)
    {
        var bytes = new byte[Stride * Height];
        (bytes[0], bytes[1], bytes[2]) = (TopLeft.B, TopLeft.G, TopLeft.R);
        var frame = new ScreenFrame();

        new ScreenImage(bytes, Stride, Width, Height).CopyTo(frame, (ScreenRotation)quarterTurns, timestamp: 7);

        Assert.Equal((width, height, 7L), (frame.Width, frame.Height, frame.Timestamp));
        Assert.Equal((y * width) + x, frame.Pixels.IndexOf(TopLeft));
    }
}
