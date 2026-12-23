using BuurmansRgb.Core;
using BuurmansRgb.Screen.Protocol;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Screen.Tests.Protocol;

public sealed class FrameMessageTests
{
    private readonly byte[] _buffer = new byte[FrameMessage.MaximumLength];

    [Fact]
    public void ReadPixels_WhenMessageCameFromWrite_GivesTheSameFrame()
    {
        var sent = new ScreenFrame();
        TestColors.Twelve.ToArray().CopyTo(sent.Resize(4, 3, timestamp: long.MaxValue - 1));
        var received = new ScreenFrame();

        var length = FrameMessage.Write(slot: 9, sent, _buffer);
        var isValid = FrameHeader.TryRead(_buffer, out var header);
        FrameMessage.ReadPixels(header, _buffer.AsSpan(FrameHeader.Length), received);

        Assert.True(isValid);
        Assert.Equal(FrameHeader.Length + (4 * 3 * FrameMessage.BytesPerPixel), length);
        Assert.Equal(new FrameHeader(9, 4, 3, long.MaxValue - 1), header);
        Assert.Equal(sent.Pixels, received.Pixels);
    }

    [Theory]
    [InlineData(0, 4, 3)]
    [InlineData(0x53, 0, 3)]
    [InlineData(0x53, 4, 0)]
    [InlineData(0x53, 81, 3)]
    public void TryRead_WhenTheHeaderIsWrong_ReturnsFalse(byte marker, byte width, byte height)
    {
        (_buffer[0], _buffer[2], _buffer[3]) = (marker, width, height);

        Assert.False(FrameHeader.TryRead(_buffer, out _));
    }

    [Fact]
    public void Write_WhenCalledForEveryImage_AllocatesNothing()
    {
        var frame = new ScreenFrame();
        frame.Resize(60, 33, timestamp: 1).Fill(TestColors.Blue);

        var allocated = Allocations.During(() => FrameMessage.Write(slot: 0, frame, _buffer));

        Assert.Equal(0, allocated);
    }
}
