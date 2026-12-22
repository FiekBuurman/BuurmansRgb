using BuurmansRgb.Core;

namespace BuurmansRgb.Providers.Wled;

internal sealed class WledFrame
{
    private readonly byte[][] _packets;

    public WledFrame(int ledCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ledCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ledCount, WledPacket.MaxLedCount);
        LedCount = ledCount;
        _packets = new byte[WledPacket.CountFor(ledCount)][];
        for (var index = 0; index < _packets.Length; index++)
        {
            _packets[index] = new byte[WledPacket.LengthFor(LedsIn(index))];
        }

        Write([]);
    }

    public int LedCount { get; }

    public int PacketCount => _packets.Length;

    public ReadOnlySpan<byte> Packet(int index) => _packets[index];

    // Colors past LedCount are left out; LEDs without a color are black.
    public void Write(ReadOnlySpan<RgbColor> colors)
    {
        for (var index = 0; index < _packets.Length; index++)
        {
            var startIndex = StartOf(index);
            var given = Math.Clamp(colors.Length - startIndex, 0, LedsIn(index));
            WledPacket.Write(_packets[index], startIndex, given == 0 ? [] : colors.Slice(startIndex, given));
        }
    }

    private static int StartOf(int packetIndex) => packetIndex * WledPacket.MaxLedsPerPacket;

    private int LedsIn(int packetIndex) => Math.Min(WledPacket.MaxLedsPerPacket, LedCount - StartOf(packetIndex));
}
