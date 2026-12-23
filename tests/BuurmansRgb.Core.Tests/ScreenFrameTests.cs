namespace BuurmansRgb.Core.Tests;

public sealed class ScreenFrameTests
{
    [Fact]
    public void CopyTo_WhenTheTargetHadAnotherSize_CopiesSizeTimeAndPixels()
    {
        // Arrange
        var source = new ScreenFrame();
        source.Resize(2, 1, timestamp: 7).Fill(Red);
        var target = new ScreenFrame();
        target.Resize(3, 3, timestamp: 1).Fill(Blue);

        // Act
        source.CopyTo(target);

        // Assert
        Assert.Equal((2, 1, 7L), (target.Width, target.Height, target.Timestamp));
        Assert.Equal([Red, Red], target.Pixels);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(ScreenFrame.MaximumLongSide + 1, 1)]
    [InlineData(1, ScreenFrame.MaximumLongSide + 1)]
    public void Resize_WhenASideIsOutOfRange_Throws(int width, int height)
    {
        var frame = new ScreenFrame();

        Assert.Throws<ArgumentOutOfRangeException>(() => { frame.Resize(width, height, timestamp: 1); });
    }

    [Fact]
    public void Clear_WhenItHeldAnImage_IsEmpty()
    {
        // Arrange
        var frame = new ScreenFrame();
        frame.Resize(2, 2, timestamp: 7).Fill(Red);

        // Act
        frame.Clear();

        // Assert
        Assert.Equal(0, frame.Timestamp);
        Assert.True(frame.Pixels.IsEmpty);
    }
}
