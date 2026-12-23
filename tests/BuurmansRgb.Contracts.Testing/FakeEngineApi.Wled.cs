using BuurmansRgb.Core;

namespace BuurmansRgb.Contracts.Testing;

// The WLEDs added on Apparaten, and the addresses a WLED answers at.
public sealed partial class FakeEngineApi
{
    public event EventHandler? WledDevicesChanged;

    public bool HasWledDevicesSubscribers => WledDevicesChanged is not null;

    // What GetWledDevicesAsync gives; like the engine, AddWledAsync and RemoveWledAsync change it.
    public List<WledDeviceInfo> WledDevices { get; set; } = [];

    // What an address answers, by the address as it is typed; any other address is Unreachable.
    public Dictionary<string, WledProbeResult> WledProbes { get; } = [];

    // When set, trying or adding an address answers once this task completes, like a WLED that
    // takes its time.
    public Task? WledProbeGate { get; set; }

    // Off: like an engine before WLED, which does not know the WLED calls.
    public bool KnowsWled { get; set; } = true;

    public void RaiseWledDevicesChanged() => WledDevicesChanged?.Invoke(this, EventArgs.Empty);

    public Task<IReadOnlyList<WledDeviceInfo>> GetWledDevicesAsync(CancellationToken ct = default) =>
        KnowsWled
            ? Task.FromResult<IReadOnlyList<WledDeviceInfo>>([.. WledDevices])
            : Task.FromException<IReadOnlyList<WledDeviceInfo>>(MethodNotFound(nameof(GetWledDevicesAsync)));

    public async Task<WledProbeResult> TryWledAsync(string address, CancellationToken ct = default)
    {
        ThrowWhenUnknown(nameof(TryWledAsync));
        await Record($"wled try {address}");
        return await ProbeAsync(address);
    }

    // Like the engine: a WLED that answers is added once, with a device the lighting shows.
    public async Task<WledProbeResult> AddWledAsync(string address, CancellationToken ct = default)
    {
        ThrowWhenUnknown(nameof(AddWledAsync));
        await Record($"wled add {address}");
        var probe = await ProbeAsync(address);
        if (probe.Outcome != WledProbeOutcome.Found)
        {
            return probe;
        }

        if (WledDevices.Exists(wled => wled.Host == address))
        {
            return probe with { Outcome = WledProbeOutcome.AlreadyAdded };
        }

        var id = $"wled:{address}";
        var name = probe.Name ?? address;
        WledDevices.Add(new WledDeviceInfo(address, id, name, probe.LedCount, true));
        Devices = [.. Devices, new DeviceInfo(id, name, DeviceType.LedStrip, probe.LedCount, [RgbZone.Fixed("Strip", probe.LedCount)]) { Source = DeviceSource.Hardware, IsWled = true }];
        RaiseWledDevicesChanged();
        RaiseDevicesChanged();
        return probe with { Outcome = WledProbeOutcome.Added };
    }

    // Like the engine: by device id or address, and nothing for one it does not know.
    public async Task RemoveWledAsync(string idOrHost, CancellationToken ct = default)
    {
        ThrowWhenUnknown(nameof(RemoveWledAsync));
        await Record($"wled remove {idOrHost}");
        var removed = WledDevices.FindAll(wled => wled.Id == idOrHost || wled.Host == idOrHost);
        if (removed.Count == 0)
        {
            return;
        }

        WledDevices.RemoveAll(removed.Contains);
        Devices = [.. Devices.Where(device => !removed.Exists(wled => wled.Id == device.Id))];
        RaiseWledDevicesChanged();
        RaiseDevicesChanged();
    }

    private async Task<WledProbeResult> ProbeAsync(string address)
    {
        if (WledProbeGate is { } gate)
        {
            await gate;
        }

        return WledProbes.TryGetValue(address, out var probe) ? probe : new WledProbeResult(WledProbeOutcome.Unreachable);
    }

    private void ThrowWhenUnknown(string method)
    {
        if (!KnowsWled)
        {
            throw MethodNotFound(method);
        }
    }
}
