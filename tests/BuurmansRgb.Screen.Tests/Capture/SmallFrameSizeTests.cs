using BuurmansRgb.Capture.Frames;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class SmallFrameSizeTests
{
    [Theory]
    [InlineData(1920, 1080, 5, 60, 33)]
    [InlineData(2560, 1440, 5, 80, 45)]
    [InlineData(3840, 2160, 6, 60, 33)]
    [InlineData(1080, 1920, 5, 33, 60)]
    [InlineData(5120, 1440, 6, 80, 22)]
    public void FromDesktop_WhenDesktopIsLarge_ReturnsMipLevelWithinLimit(int width, int height, int mipLevel, int smallWidth, int smallHeight)
    {
        var size = SmallFrameSize.FromDesktop(width, height);

        Assert.Equal(new SmallFrameSize(mipLevel, smallWidth, smallHeight), size);
    }

    [Fact]
    public void FromDesktop_WhenDesktopIsVeryNarrow_KeepsOnePixel()
    {
        var size = SmallFrameSize.FromDesktop(4096, 8);

        Assert.Equal(1, size.Height);
    }
}
