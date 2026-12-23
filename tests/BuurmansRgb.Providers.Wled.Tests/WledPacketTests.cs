using BuurmansRgb.Core;

namespace BuurmansRgb.Providers.Wled.Tests;

public sealed class WledPacketTests
{
    [Fact]
    public void Write_WhenGivenColors_WritesTheDnrgbHeaderAndTheColors()
    {
        var packet = new byte[WledPacket.LengthFor(2)];

        WledPacket.Write(packet, 0, [Red, new RgbColor(1, 2, 3)]);

        Assert.Equal([4, 2, 0, 0, 255, 0, 0, 1, 2, 3], packet);
    }

    [Fact]
    public void Write_WhenTheStartIndexNeedsTwoBytes_WritesItBigEndian()
    {
        var packet = new byte[WledPacket.LengthFor(1)];

        WledPacket.Write(packet, 0x1E9, [Blue]);

        Assert.Equal([4, 2, 0x01, 0xE9, 0, 0, 255], packet);
    }

    [Fact]
    public void Write_WhenGivenFewerColorsThanThePacketHolds_MakesTheRestBlack()
    {
        var packet = Enumerable.Repeat((byte)7, WledPacket.LengthFor(2)).ToArray();

        WledPacket.Write(packet, 0, [Green]);

        Assert.Equal([4, 2, 0, 0, 0, 255, 0, 0, 0, 0], packet);
    }

    [Fact]
    public void Write_WhenGivenMoreColorsThanOnePacketHolds_Throws()
    {
        var packet = new byte[WledPacket.LengthFor(WledPacket.MaxLedsPerPacket)];
        var colors = new RgbColor[WledPacket.MaxLedsPerPacket + 1];

        Assert.Throws<ArgumentOutOfRangeException>(() => WledPacket.Write(packet, 0, colors));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(489, 1)]
    [InlineData(490, 2)]
    [InlineData(978, 2)]
    [InlineData(979, 3)]
    public void CountFor_WhenGivenALedCount_NeedsAPacketPer489Leds(int ledCount, int expected)
    {
        var count = WledPacket.CountFor(ledCount);

        Assert.Equal(expected, count);
    }
}
