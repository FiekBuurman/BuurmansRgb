using System.Diagnostics.CodeAnalysis;

namespace BuurmansRgb.Core;

public sealed record RgbDevice(string Id, string Name, DeviceType Type, IReadOnlyList<RgbZone> Zones, int LedCount)
{
    public const string WledIdPrefix = "wled:";

    public RgbDevice(string id, string name, DeviceType type, IReadOnlyList<RgbZone> zones)
        : this(id, name, type, zones, zones.Sum(zone => zone.LedCount))
    {
    }

    public required DeviceSource Source { get; init; }

    // Null when the provider does not know it, as with the simulated devices.
    public DeviceLocation? Location { get; init; }

    // False for a device without a mode in which its LEDs take colors from outside, such as an
    // OpenRGB device without a "Direct" or "Custom" mode: it gets the colors, but may keep showing
    // an effect of its own.
    public bool HasDirectMode { get; init; } = true;

    public bool IsWled { get; init; }

    public RgbZone GetZone(int zoneIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(zoneIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(zoneIndex, Zones.Count);
        return Zones[zoneIndex];
    }

    // False for an index the device has no zone at, instead of an exception.
    public bool TryGetZone(int zoneIndex, [NotNullWhen(true)] out RgbZone? zone)
    {
        if (zoneIndex >= 0 && zoneIndex < Zones.Count)
        {
            zone = Zones[zoneIndex];
            return true;
        }

        zone = null;
        return false;
    }

    // The same device with another length for one zone; that zone must be able to hold it. The
    // LED names of that zone belonged to the old length, so they go.
    public RgbDevice WithZoneLength(int zoneIndex, int ledCount)
    {
        var zone = GetZone(zoneIndex);
        zone.ThrowIfCannotHold(ledCount);
        RgbZone[] zones = [.. Zones];
        zones[zoneIndex] = zone with { LedCount = ledCount, LedNames = null };
        return this with { Zones = zones, LedCount = zones.Sum(each => each.LedCount) };
    }
}
