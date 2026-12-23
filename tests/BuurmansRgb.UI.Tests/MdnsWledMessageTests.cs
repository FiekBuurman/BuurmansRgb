using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

public sealed class MdnsWledMessageTests
{
    private const string Mac = "a842e3010203";
    private const string ServiceType = "_wled._tcp.local";
    private const string Service = $"WLED-Bureau.{ServiceType}";
    private const string Host = "wled-bureau.local";

    [Fact]
    public void CreateQuery_AsksOneQuestionForWled()
    {
        var query = MdnsWledMessage.CreateQuery();

        byte[] expected =
        [
            0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
            5, .. "_wled"u8, 4, .. "_tcp"u8, 5, .. "local"u8, 0,
            0, 12, 0, 1,
        ];
        Assert.Equal(expected, query);
    }

    [Fact]
    public void Read_WhenAWledAnswers_GivesItsHostAddressAndId()
    {
        var found = MdnsWledMessage.Read(MdnsPacket.ForWled("WLED-Bureau", "WLED-Bureau.local", "A842E3010203", "192.168.1.50"));

        Assert.Equal([new FoundWled(Host, "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Fact]
    public void Read_WhenTheNamesAreCompressed_FollowsThem()
    {
        byte[] service = MdnsPacket.Name(Service);
        var localOffset = MdnsPacket.FirstRecord + service.Length - "\u0005local\0".Length;
        var packet = new MdnsPacket();
        packet.Record(service, MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, 11, .. "wled-bureau"u8, .. MdnsPacket.Pointer(localOffset)]);
        var hostOffset = packet.Length - "\u000bwled-bureau".Length - sizeof(ushort);
        packet.Record(MdnsPacket.Pointer(MdnsPacket.FirstRecord), MdnsPacket.TextType, [16, .. "mac=a842e3010203"u8]);
        packet.Record(MdnsPacket.Pointer(hostOffset), MdnsPacket.AddressType, [192, 168, 1, 50]);

        var found = MdnsWledMessage.Read(packet.ToBytes());

        Assert.Equal([new FoundWled(Host, "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Fact]
    public void Read_WhenAnEsp32Answers_FindsTheWled()
    {
        var packet = new MdnsPacket().Record(
            MdnsPacket.Name(ServiceType),
            MdnsPacket.PointerType,
            [11, .. "WLED-Bureau"u8, .. MdnsPacket.Pointer(MdnsPacket.FirstRecord)],
            recordClass: MdnsPacket.InternetClass);
        var service = MdnsPacket.Pointer(packet.LastDataOffset);
        var local = MdnsPacket.Pointer(MdnsPacket.FirstRecord + "\u0005_wled\u0004_tcp".Length);
        packet.Record(service, MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, 11, .. "wled-bureau"u8, .. local]);
        var host = MdnsPacket.Pointer(packet.LastDataOffset + 6);
        packet
            .Record(service, MdnsPacket.TextType, [16, .. "mac=a842e3010203"u8])
            .Additional(host, MdnsPacket.AddressType, [192, 168, 1, 50])
            .Additional(host, MdnsPacket.Ipv6AddressType, [0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0xAA, 0x42, 0xE3, 0xFF, 0xFE, 1, 2, 3]);

        var found = MdnsWledMessage.Read(packet.ToBytes());

        Assert.Equal([new FoundWled(Host, "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Fact]
    public void Read_WhenAnEsp8266RepeatsTheQuestion_FindsTheWled()
    {
        const uint timeToLive = 10;
        const ushort recordClass = MdnsPacket.InternetClass;
        var service = MdnsPacket.Name(Service);
        var host = MdnsPacket.Name(Host);
        var packet = new MdnsPacket()
            .Question(MdnsPacket.Name(ServiceType), MdnsPacket.PointerType)
            .Record(MdnsPacket.Name(ServiceType), MdnsPacket.PointerType, service, timeToLive, recordClass)
            .Additional(service, MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, .. host], timeToLive, recordClass)
            .Additional(service, MdnsPacket.TextType, [16, .. "mac=a842e3010203"u8], timeToLive, recordClass)
            .Additional(host, MdnsPacket.AddressType, [192, 168, 1, 50], timeToLive, recordClass)
            .ToBytes();

        var found = MdnsWledMessage.Read(packet);

        Assert.Equal([new FoundWled(Host, "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Fact]
    public void Read_WhenTwoWledsAreInOnePacket_GivesBoth()
    {
        var packet = new MdnsPacket()
            .Service("a._wled._tcp.local", "wled-a.local")
            .Service("b._wled._tcp.local", "wled-b.local")
            .Address("wled-b.local", "192.168.1.51")
            .ToBytes();

        var found = MdnsWledMessage.Read(packet);

        Assert.Equal([new FoundWled("wled-a.local", null, null), new FoundWled("wled-b.local", "192.168.1.51", null)], found);
    }

    [Theory]
    [InlineData("printer._ipp._tcp.local")]
    [InlineData("_wled._tcp.local")]
    [InlineData("a._wled._tcp.local.evil.example")]
    public void Read_WhenAnotherServiceAnswers_GivesNothing(string service)
    {
        var packet = new MdnsPacket().Service(service, Host).Address(Host, "192.168.1.50").ToBytes();

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("wled.evil.local")]
    [InlineData("wled bureau.local")]
    [InlineData("wled/%2f.local")]
    [InlineData("wled@evil.local")]
    [InlineData("wled:80.local")]
    [InlineData("wl\u00ebd.local")]
    [InlineData("wled\n.local")]
    [InlineData("-wled.local")]
    [InlineData("wled-.local")]
    [InlineData("_wled.local")]
    [InlineData("wled_.local")]
    [InlineData("local")]
    public void Read_WhenTheHostIsNoPlainLocalName_GivesOnlyTheIpAddress(string host)
    {
        var found = MdnsWledMessage.Read(MdnsPacket.ForWled("WLED", host, Mac, "192.168.1.50"));

        Assert.Equal([new FoundWled(null, "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Fact]
    public void Read_WhenTheHostHasAnUnderscore_KeepsTheName()
    {
        var found = MdnsWledMessage.Read(MdnsPacket.ForWled("WLED", "WLED_Bureau.local", Mac, "192.168.1.50"));

        Assert.Equal([new FoundWled("wled_bureau.local", "192.168.1.50", $"wled:{Mac}")], found);
    }

    [Theory]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.5", true)]
    [InlineData("172.31.255.5", true)]
    [InlineData("192.168.4.1", true)]
    [InlineData("169.254.7.7", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("172.32.0.5", false)]
    [InlineData("192.169.1.5", false)]
    [InlineData("224.0.0.251", false)]
    [InlineData("255.255.255.255", false)]
    public void Read_WithAnIpAddress_KeepsOnlyOneOfAHomeNetwork(string ipAddress, bool isKept)
    {
        var found = Assert.Single(MdnsWledMessage.Read(MdnsPacket.ForWled("WLED", Host, Mac, ipAddress)));

        Assert.Equal(isKept ? ipAddress : null, found.IpAddress);
        Assert.Equal(Host, found.Host);
    }

    [Fact]
    public void Read_WhenNeitherHostNorAddressIsUsable_GivesNothing()
    {
        Assert.Empty(MdnsWledMessage.Read(MdnsPacket.ForWled("WLED", "evil.example", Mac, "8.8.8.8")));
    }

    [Theory]
    [InlineData("a842e301020")]
    [InlineData("a842e30102030")]
    [InlineData("a842e301020g")]
    [InlineData("a8:42:e3:01:02:03")]
    [InlineData("")]
    public void Read_WhenTheMacIsNotTwelveHexDigits_HasNoId(string mac)
    {
        var found = Assert.Single(MdnsWledMessage.Read(MdnsPacket.ForWled("WLED", Host, mac, "192.168.1.50")));

        Assert.Null(found.Id);
    }

    [Fact]
    public void Read_WhenTheWledSaysGoodbye_GivesNothing()
    {
        var packet = new MdnsPacket()
            .Record(MdnsPacket.Name(Service), MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, .. MdnsPacket.Name(Host)], timeToLive: 0)
            .ToBytes();

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Fact]
    public void Read_WhenThePacketIsAQuestion_GivesNothing()
    {
        var packet = MdnsPacket.ForWled("WLED", Host, Mac, "192.168.1.50");
        packet[2] = 0;

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Fact]
    public void Read_WhenThePacketIsCutOffAnywhere_GivesNothing()
    {
        var packet = MdnsPacket.ForWled("WLED", Host, Mac, "192.168.1.50");

        for (var length = 0; length < packet.Length; length++)
        {
            Assert.Empty(MdnsWledMessage.Read(packet.AsSpan(0, length)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(500)]
    public void Read_WhenANamePointsAtItselfOrFurtherOn_GivesNothing(int distance)
    {
        var packet = new MdnsPacket()
            .Record(MdnsPacket.Pointer(MdnsPacket.FirstRecord + distance), MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, .. MdnsPacket.Name(Host)])
            .ToBytes();

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Fact]
    public void Read_WhenANameLoopsThroughALabel_GivesNothing()
    {
        byte[] loop = [1, (byte)'a', .. MdnsPacket.Pointer(MdnsPacket.FirstRecord)];
        var packet = new MdnsPacket().Record(loop, MdnsPacket.ServiceType, [0, 0, 0, 0, 0, 80, .. MdnsPacket.Name(Host)]).ToBytes();

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Fact]
    public void Read_WhenANameIsTooLong_GivesNothing()
    {
        var tooLong = string.Join('.', Enumerable.Repeat(new string('a', 63), 4)) + "." + Service;
        var packet = new MdnsPacket().Service(tooLong, Host).Service(Service, Host).ToBytes();

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    [Fact]
    public void Read_WhenTheHostIsLongerThanItsRecord_GivesNothing()
    {
        var packet = new MdnsPacket().Service(Service, Host).ToBytes();
        packet[MdnsPacket.FirstRecord + MdnsPacket.Name(Service).Length + 9]--;

        Assert.Empty(MdnsWledMessage.Read(packet));
    }

    // A fixed seed, so a packet that ever goes wrong comes back at the next run.
    [Fact]
    public void Read_WhenBytesAreChangedAtRandom_NeverThrowsNorGivesAnUnsafeAddress()
    {
        var random = new Random(20261223);
        var original = MdnsPacket.ForWled("WLED", Host, Mac, "192.168.1.50");

        for (var round = 0; round < 20_000; round++)
        {
            var packet = original.ToArray();
            for (var change = random.Next(1, 6); change > 0; change--)
            {
                packet[random.Next(packet.Length)] = (byte)random.Next(256);
            }

            foreach (var wled in MdnsWledMessage.Read(packet))
            {
                Assert.Matches(@"\A([a-z0-9][a-z0-9_-]*\.local)?\z", wled.Host ?? string.Empty);
                Assert.Matches(@"\A([0-9.]{7,15})?\z", wled.IpAddress ?? string.Empty);
                Assert.Matches(@"\A(wled:[0-9a-f]{12})?\z", wled.Id ?? string.Empty);
            }
        }
    }
}
