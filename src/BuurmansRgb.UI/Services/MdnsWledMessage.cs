using System.Buffers.Binary;
using System.Net;
using System.Text;
using BuurmansRgb.Core;

namespace BuurmansRgb.UI.Services;

// Anything on the network can answer, so a packet that is not right in every part gives nothing,
// and only plain .local names and private or link-local IPv4 addresses get out of it.
internal static class MdnsWledMessage
{
    public const int MaxLength = 9000;

    private const string ServiceName = "_wled._tcp.local";
    private const string HostSuffix = ".local";
    private const string MacKey = "mac=";
    private const int MacLength = 12;
    private const int MaxLabelLength = 63;
    private const int HeaderLength = 12;
    private const int QuestionCountOffset = 4;
    private const int IpAddressLength = 4;

    private const ushort AddressType = 1;
    private const ushort PointerType = 12;
    private const ushort TextType = 16;
    private const ushort ServiceType = 33;
    private const ushort InternetClass = 1;
    private const ushort ClassMask = 0x7FFF;
    private const ushort ResponseAndOpcodeMask = 0xF800;
    private const ushort Response = 0x8000;

    public static byte[] CreateQuery()
    {
        List<byte> packet = [.. new byte[HeaderLength]];
        packet[QuestionCountOffset + 1] = 1;
        foreach (var label in ServiceName.Split('.'))
        {
            packet.Add((byte)label.Length);
            packet.AddRange(Encoding.ASCII.GetBytes(label));
        }

        packet.AddRange([0, 0, (byte)PointerType, 0, (byte)InternetClass]);
        return [.. packet];
    }

    public static IReadOnlyList<FoundWled> Read(ReadOnlySpan<byte> packet)
    {
        var reader = new MdnsReader(packet);
        if (!reader.TryReadUInt16(out _)
            || !reader.TryReadUInt16(out var flags)
            || (flags & ResponseAndOpcodeMask) != Response
            || !reader.TryReadUInt16(out var questions)
            || !reader.TryReadUInt16(out var answers)
            || !reader.TryReadUInt16(out var authorities)
            || !reader.TryReadUInt16(out var additionals))
        {
            return [];
        }

        for (var i = 0; i < questions; i++)
        {
            if (!reader.TryReadName(out _) || !reader.TryReadUInt32(out _))
            {
                return [];
            }
        }

        var records = new Records();
        for (var i = 0; i < answers + authorities + additionals; i++)
        {
            if (!TryReadRecord(ref reader, records))
            {
                return [];
            }
        }

        return records.ToFound();
    }

    private static bool TryReadRecord(ref MdnsReader reader, Records records)
    {
        if (!reader.TryReadName(out var name)
            || !reader.TryReadUInt16(out var type)
            || !reader.TryReadUInt16(out var recordClass)
            || !reader.TryReadUInt32(out var timeToLive)
            || !reader.TryReadUInt16(out var length))
        {
            return false;
        }

        var isCurrent = (recordClass & ClassMask) == InternetClass && timeToLive > 0;
        if (type == ServiceType && isCurrent && IsWledService(name))
        {
            return TryReadHost(ref reader, length, name, records);
        }

        if (!reader.TryReadBytes(length, out var data))
        {
            return false;
        }

        if (type == TextType && isCurrent && IsWledService(name))
        {
            return TryReadMac(data, name, records);
        }

        if (type == AddressType && isCurrent)
        {
            if (data.Length != IpAddressLength)
            {
                return false;
            }

            if (IsHomeAddress(data))
            {
                records.IpAddresses.TryAdd(name, new IPAddress(data).ToString());
            }
        }

        return true;
    }

    private static bool TryReadHost(ref MdnsReader reader, int length, string service, Records records)
    {
        var end = reader.Position + length;
        if (!reader.TryReadUInt32(out _) || !reader.TryReadUInt16(out _) || !reader.TryReadName(out var host) || reader.Position != end)
        {
            return false;
        }

        records.Hosts.TryAdd(service, host);
        return true;
    }

    private static bool TryReadMac(ReadOnlySpan<byte> data, string service, Records records)
    {
        while (data.Length > 0)
        {
            var length = data[0];
            if (length >= data.Length)
            {
                return false;
            }

            var text = Encoding.Latin1.GetString(data.Slice(1, length));
            if (text.StartsWith(MacKey, StringComparison.OrdinalIgnoreCase)
                && text[MacKey.Length..] is { Length: MacLength } mac
                && mac.All(char.IsAsciiHexDigit))
            {
                records.Macs.TryAdd(service, mac.ToLowerInvariant());
            }

            data = data[(1 + length)..];
        }

        return true;
    }

    private static bool IsWledService(string name) => name.EndsWith("." + ServiceName, StringComparison.OrdinalIgnoreCase);

    private static string? SafeHost(string name)
    {
        if (!name.EndsWith(HostSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var label = name[..^HostSuffix.Length];
        return label.Length is > 0 and <= MaxLabelLength
            && label.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
            && char.IsAsciiLetterOrDigit(label[0])
            && char.IsAsciiLetterOrDigit(label[^1])
                ? name.ToLowerInvariant()
                : null;
    }

    private static bool IsHomeAddress(ReadOnlySpan<byte> address) => BinaryPrimitives.ReadUInt16BigEndian(address) switch
    {
        >= 0x0A00 and <= 0x0AFF => true,
        >= 0xAC10 and <= 0xAC1F => true,
        0xC0A8 or 0xA9FE => true,
        _ => false,
    };

    private sealed class Records
    {
        public Dictionary<string, string> Hosts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Macs { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> IpAddresses { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<FoundWled> ToFound() =>
        [
            .. Hosts
                .Select(service => new FoundWled(
                    SafeHost(service.Value),
                    IpAddresses.GetValueOrDefault(service.Value),
                    Macs.TryGetValue(service.Key, out var mac) ? RgbDevice.WledIdPrefix + mac : null))
                .Where(wled => wled.Host is not null || wled.IpAddress is not null),
        ];
    }
}
