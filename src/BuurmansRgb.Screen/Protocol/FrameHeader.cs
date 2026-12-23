using System.Buffers.Binary;
using BuurmansRgb.Core;

namespace BuurmansRgb.Screen.Protocol;

public readonly record struct FrameHeader(byte Slot, int Width, int Height, long Timestamp)
{
    public const int Length = 12;

    private const byte Marker = 0x53;

    public int PixelBytes => Width * Height * FrameMessage.BytesPerPixel;

    public static bool TryRead(ReadOnlySpan<byte> source, out FrameHeader header)
    {
        header = new FrameHeader(source[1], source[2], source[3], BinaryPrimitives.ReadInt64LittleEndian(source[4..]));
        return source[0] == Marker && ScreenFrame.IsValidSide(header.Width) && ScreenFrame.IsValidSide(header.Height);
    }

    internal void Write(Span<byte> target)
    {
        target[0] = Marker;
        target[1] = Slot;
        target[2] = (byte)Width;
        target[3] = (byte)Height;
        BinaryPrimitives.WriteInt64LittleEndian(target[4..], Timestamp);
    }
}
