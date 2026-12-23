using BuurmansRgb.Providers.Wled;

namespace BuurmansRgb.Engine.Settings;

// One WLED in "wledDevices": the "host" the user added it at, and the "id", "name" and "ledCount"
// it told the last time it answered, so Apparaten shows its name while it is not reachable. A value
// of the wrong type reads as null (LenientJson); a WLED without a host is left out.
internal sealed record WledDeviceSettings
{
    public string? Host { get; set; }

    public string? Id { get; set; }

    public string? Name { get; set; }

    public int? LedCount { get; set; }

    public static WledDeviceSettings From(WledEntry entry) => new()
    {
        Host = entry.Host,
        Id = entry.Id,
        Name = entry.Name,
        LedCount = entry.LedCount > 0 ? entry.LedCount : null,
    };

    public WledEntry? ToEntry() =>
        string.IsNullOrWhiteSpace(Host) ? null : new WledEntry(Host, Id, Name, Math.Max(LedCount ?? 0, 0));
}
