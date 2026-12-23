using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace BuurmansRgb.UI.Tests;

internal sealed class MdnsPacket
{
    public const ushort AddressType = 1;
    public const ushort TextType = 16;
    public const ushort ServiceType = 33;

    private const int HeaderLength = 12;
    private const int AnswerCountOffset = 6;

    private readonly List<byte> _bytes = [0, 0, 0x84, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    private ushort _answers;

    public static byte[] ForWled(string instance, string host, string? mac, string? ipAddress)
    {
        var service = $"{instance}._wled._tcp.local";
        var packet = new MdnsPacket().Service(service, host);
        if (mac is not null)
        {
            packet.Text(service, $"mac={mac}");
        }

        if (ipAddress is not null)
        {
            packet.Address(host, ipAddress);
        }

        return packet.ToBytes();
    }

    public static byte[] Name(string name) =>
        [.. name.Split('.').SelectMany(label => (byte[])[(byte)label.Length, .. Encoding.Latin1.GetBytes(label)]), 0];

    public MdnsPacket Service(string service, string host) => Record(Name(service), ServiceType, [0, 0, 0, 0, 0, 80, .. Name(host)]);

    public MdnsPacket Text(string service, string text) =>
        Record(Name(service), TextType, [(byte)text.Length, .. Encoding.Latin1.GetBytes(text)]);

    public MdnsPacket Address(string host, string ipAddress) => Record(Name(host), AddressType, IPAddress.Parse(ipAddress).GetAddressBytes());

    public MdnsPacket Record(byte[] name, ushort type, byte[] data, uint timeToLive = 120)
    {
        _bytes.AddRange(name);
        AddUInt16(type);
        AddUInt16(0x8001);
        AddUInt16((ushort)(timeToLive >> 16));
        AddUInt16((ushort)timeToLive);
        AddUInt16((ushort)data.Length);
        _bytes.AddRange(data);
        _answers++;
        return this;
    }

    public int Length => _bytes.Count;

    public byte[] ToBytes()
    {
        var packet = _bytes.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(AnswerCountOffset), _answers);
        return packet;
    }

    public static byte[] Pointer(int offset) => [(byte)(0xC0 | (offset >> 8)), (byte)offset];

    public static int FirstRecord => HeaderLength;

    private void AddUInt16(ushort value)
    {
        _bytes.Add((byte)(value >> 8));
        _bytes.Add((byte)value);
    }
}
