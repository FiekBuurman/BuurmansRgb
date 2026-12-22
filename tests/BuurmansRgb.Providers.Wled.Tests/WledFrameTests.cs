using BuurmansRgb.Core;

namespace BuurmansRgb.Providers.Wled.Tests;

public sealed class WledFrameTests
{
    [Fact]
    public void Constructor_WhenMade_HoldsABlackFrame()
    {
        var frame = new WledFrame(3);

        Assert.Equal([4, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], frame.Packet(0).ToArray());
    }

    [Fact]
    public void Write_WhenTheStripFitsInOnePacket_SendsOnePacket()
    {
        var frame = new WledFrame(100);

        frame.Write(Enumerable.Repeat(Red, 100).ToArray());

        Assert.Equal(1, frame.PacketCount);
        Assert.Equal(WledPacket.LengthFor(100), frame.Packet(0).Length);
    }

    [Fact]
    public void Write_WhenTheStripIsLongerThan489Leds_SplitsItWithAStartIndexPerPacket()
    {
        var frame = new WledFrame(1000);
        var colors = Enumerable.Range(0, 1000).Select(index => new RgbColor((byte)index, (byte)(index >> 8), 0)).ToArray();

        frame.Write(colors);

        Assert.Equal(3, frame.PacketCount);
        Assert.Equal([489, 489, 22], Enumerable.Range(0, 3).Select(index => LedsIn(frame.Packet(index))));
        Assert.Equal([0, 489, 978], Enumerable.Range(0, 3).Select(index => StartIndexOf(frame.Packet(index))));
        Assert.Equal(colors[489], FirstColorOf(frame.Packet(1)));
        Assert.Equal(colors[978], FirstColorOf(frame.Packet(2)));
    }

    [Fact]
    public void Write_WhenGivenFewerColorsThanLeds_MakesTheRestBlack()
    {
        var frame = new WledFrame(600);
        frame.Write(Enumerable.Repeat(Red, 600).ToArray());

        frame.Write([Blue]);

        Assert.Equal(Blue, FirstColorOf(frame.Packet(0)));
        Assert.All(frame.Packet(0)[(WledPacket.HeaderLength + WledPacket.BytesPerLed)..].ToArray(), value => Assert.Equal(0, value));
        Assert.All(frame.Packet(1)[WledPacket.HeaderLength..].ToArray(), value => Assert.Equal(0, value));
    }

    [Fact]
    public void Write_WhenGivenMoreColorsThanLeds_LeavesTheRestOut()
    {
        var frame = new WledFrame(2);

        frame.Write([Red, Green, Blue]);

        Assert.Equal([4, 2, 0, 0, 255, 0, 0, 0, 255, 0], frame.Packet(0).ToArray());
    }

    [Fact]
    public void Write_WhenWritingAFrame_AllocatesNothing()
    {
        var frame = new WledFrame(1000);
        var colors = Enumerable.Repeat(Orange, 1000).ToArray();
        frame.Write(colors);

        var allocated = Allocations.During(() =>
        {
            for (var index = 0; index < 300; index++)
            {
                frame.Write(colors);
            }
        });

        Assert.Equal(0, allocated);
    }

    private static int LedsIn(ReadOnlySpan<byte> packet) => (packet.Length - WledPacket.HeaderLength) / WledPacket.BytesPerLed;

    private static int StartIndexOf(ReadOnlySpan<byte> packet) => (packet[2] << 8) | packet[3];

    private static RgbColor FirstColorOf(ReadOnlySpan<byte> packet) =>
        new(packet[WledPacket.HeaderLength], packet[WledPacket.HeaderLength + 1], packet[WledPacket.HeaderLength + 2]);
}
