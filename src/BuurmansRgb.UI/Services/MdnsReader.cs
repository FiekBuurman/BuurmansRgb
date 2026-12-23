using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace BuurmansRgb.UI.Services;

internal ref struct MdnsReader(ReadOnlySpan<byte> packet)
{
    private const int MaxNameLength = 255;
    private const int LabelKindMask = 0xC0;
    private const int PointerKind = 0xC0;

    private readonly ReadOnlySpan<byte> _packet = packet;

    public int Position { get; private set; }

    public bool TryReadUInt16(out ushort value)
    {
        value = 0;
        if (!TryReadBytes(sizeof(ushort), out var bytes))
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        return true;
    }

    public bool TryReadUInt32(out uint value)
    {
        value = 0;
        if (!TryReadBytes(sizeof(uint), out var bytes))
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        return true;
    }

    public bool TryReadBytes(int count, out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (count > _packet.Length - Position)
        {
            return false;
        }

        bytes = _packet.Slice(Position, count);
        Position += count;
        return true;
    }

    public bool TryReadName([NotNullWhen(true)] out string? name)
    {
        name = null;
        var text = new StringBuilder();
        var position = Position;
        var partStart = position;
        int? end = null;
        while (position < _packet.Length)
        {
            var length = _packet[position];
            if (length == 0)
            {
                Position = end ?? position + 1;
                name = text.ToString();
                return true;
            }

            if ((length & LabelKindMask) == PointerKind)
            {
                if (position + 1 >= _packet.Length)
                {
                    return false;
                }

                // Every pointer has to go further back than the part it stands in, so a name that
                // points at itself ends here instead of going round forever.
                var target = ((length & ~LabelKindMask) << 8) | _packet[position + 1];
                if (target >= partStart)
                {
                    return false;
                }

                end ??= position + 2;
                position = target;
                partStart = target;
                continue;
            }

            if ((length & LabelKindMask) != 0
                || position + 1 + length > _packet.Length
                || text.Length + 1 + length > MaxNameLength)
            {
                return false;
            }

            if (text.Length > 0)
            {
                text.Append('.');
            }

            text.Append(Encoding.Latin1.GetString(_packet.Slice(position + 1, length)));
            position += 1 + length;
        }

        return false;
    }
}
