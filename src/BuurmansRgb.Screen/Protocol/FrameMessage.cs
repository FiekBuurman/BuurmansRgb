using System.Runtime.InteropServices;
using BuurmansRgb.Core;

namespace BuurmansRgb.Screen.Protocol;

// One small image from the capture process to the engine: the header, and then red, green and blue per pixel.
public static class FrameMessage
{
    public const int BytesPerPixel = 3;
    public const int MaximumPixelBytes = ScreenFrame.MaximumLongSide * ScreenFrame.MaximumLongSide * BytesPerPixel;
    public const int MaximumLength = FrameHeader.Length + MaximumPixelBytes;

    public static int Write(byte slot, ScreenFrame frame, Span<byte> target)
    {
        var header = new FrameHeader(slot, frame.Width, frame.Height, frame.Timestamp);
        header.Write(target);
        MemoryMarshal.AsBytes(frame.Pixels).CopyTo(target[FrameHeader.Length..]);
        return FrameHeader.Length + header.PixelBytes;
    }

    public static void ReadPixels(FrameHeader header, ReadOnlySpan<byte> source, ScreenFrame frame)
    {
        var pixels = frame.Resize(header.Width, header.Height, header.Timestamp);
        source[..header.PixelBytes].CopyTo(MemoryMarshal.AsBytes(pixels));
    }
}
