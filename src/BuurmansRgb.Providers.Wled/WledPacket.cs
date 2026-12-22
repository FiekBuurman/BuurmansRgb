using BuurmansRgb.Core;

namespace BuurmansRgb.Providers.Wled;

// WLED's UDP realtime protocol DNRGB: protocol, timeout in seconds, start index big-endian, RGB per LED.
internal static class WledPacket
{
    public const int DefaultPort = 21324;

    public const int MaxLedsPerPacket = 489;

    // The start index is two bytes, so a strip can be no longer than this.
    public const int MaxLedCount = ushort.MaxValue + 1;

    public const byte Protocol = 4;

    public const byte TimeoutSeconds = 2;

    public const int HeaderLength = 4;

    public const int BytesPerLed = 3;

    public static int CountFor(int ledCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ledCount);
        return (ledCount + MaxLedsPerPacket - 1) / MaxLedsPerPacket;
    }

    public static int LengthFor(int ledCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ledCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ledCount, MaxLedsPerPacket);
        return HeaderLength + (ledCount * BytesPerLed);
    }

    public static void Write(Span<byte> packet, int startIndex, ReadOnlySpan<RgbColor> colors)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, MaxLedCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(packet.Length, LengthFor(colors.Length));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(packet.Length, LengthFor(MaxLedsPerPacket));
        if ((packet.Length - HeaderLength) % BytesPerLed != 0)
        {
            throw new ArgumentException("A packet holds a header and three bytes per LED.", nameof(packet));
        }

        packet[0] = Protocol;
        packet[1] = TimeoutSeconds;
        packet[2] = (byte)(startIndex >> 8);
        packet[3] = (byte)startIndex;
        var offset = HeaderLength;
        foreach (var color in colors)
        {
            packet[offset] = color.R;
            packet[offset + 1] = color.G;
            packet[offset + 2] = color.B;
            offset += BytesPerLed;
        }

        packet[offset..].Clear();
    }
}
