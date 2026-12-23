using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Engine.Settings;
using BuurmansRgb.Providers.Wled;
using BuurmansRgb.Providers.Wled.Testing;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Engine.Tests;

// The engine with the WLED provider, against a WLED on the loopback.
public sealed class EngineHostWledTests : IDisposable
{
    private const string DeviceId = "wled:a842e3010203";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeWled _wled = FakeWled.Start();
    private readonly InMemorySettingsStore _store = new();
    private readonly WledDeviceProvider _provider;
    private readonly LightingController _lighting;

    public EngineHostWledTests()
    {
        _provider = TestWledProviders.Create(_time);
        _lighting = new LightingController([_provider]);
    }

    public void Dispose()
    {
        _lighting.Dispose();
        _provider.Dispose();
        _wled.Dispose();
    }

    [Fact]
    public async Task StartAsync_WithAWledInTheSettings_LightsIt()
    {
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([new WledEntry(_wled.Host, null, null, 0)]) with { Color = Orange };
        using var host = new EngineHost(_store, _lighting, wled: _provider);

        await host.StartAsync(Ct);

        await Eventually.TrueAsync(() => _lighting.Devices.Any(device => device.Id == DeviceId));
        await Eventually.TrueAsync(() => _wled.Packets.Any(packet => FirstColor(packet) == Orange));
    }

    [Fact]
    public async Task SetAllOn_WhenEverythingGoesOff_KeepsSendingBlack()
    {
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([new WledEntry(_wled.Host, null, null, 0)]) with { Color = Orange };
        using var host = new EngineHost(_store, _lighting, wled: _provider);
        await host.StartAsync(Ct);
        await Eventually.TrueAsync(() => _wled.Packets.Any(packet => FirstColor(packet) == Orange));

        _lighting.SetAllOn(false);
        await Eventually.TrueAsync(() => _wled.Packets.Count > 0 && FirstColor(_wled.Packets[^1]) == RgbColor.Black);
        _wled.ClearPackets();
        _time.Advance(WledDeviceProvider.KeepAliveInterval);

        await Eventually.TrueAsync(() => _wled.Packets.Count > 0);
        Assert.All(_wled.Packets, packet => Assert.Equal(RgbColor.Black, FirstColor(packet)));
    }

    [Fact]
    public async Task Poll_WhenAWledComesBack_GetsItsOwnColorAgain()
    {
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([new WledEntry(_wled.Host, null, null, 0)]) with { Color = Orange };
        using var host = new EngineHost(_store, _lighting, wled: _provider);
        await host.StartAsync(Ct);
        await Eventually.TrueAsync(() => _lighting.Devices.Any(device => device.Id == DeviceId));
        _lighting.SetLighting(DeviceId, lighting => lighting with { Color = Blue });
        await Eventually.TrueAsync(() => _wled.Packets.Any(packet => FirstColor(packet) == Blue));
        _wled.IsReachable = false;
        _time.Advance(WledDeviceProvider.PollInterval);
        await Eventually.TrueAsync(() => _lighting.Devices.All(device => device.Id != DeviceId));
        _wled.ClearPackets();
        _wled.IsReachable = true;

        _time.Advance(WledDeviceProvider.UnreachablePollInterval);

        await Eventually.TrueAsync(() => _wled.Packets.Any(packet => FirstColor(packet) == Blue));
        _wled.ClearPackets();
        _time.Advance(WledDeviceProvider.KeepAliveInterval);
        await Eventually.TrueAsync(() => _wled.Packets.Count > 0);
        Assert.All(_wled.Packets, packet => Assert.Equal(Blue, FirstColor(packet)));
    }

    [Fact]
    public async Task Dispose_AfterAWledWasAdded_SavesIt()
    {
        var host = new EngineHost(_store, _lighting, saveDelay: TimeSpan.FromHours(1), wled: _provider);
        await host.StartAsync(Ct);

        await _provider.AddAsync(_wled.Host, Ct);
        host.Dispose();

        Assert.Equal([new WledEntry(_wled.Host, DeviceId, "WLED-Bureau", 120)], _store.Settings.ReadWledDevices());
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task StartAsync_WhenAWledAnsweredBeforeTheHostListened_SavesWhatItTold()
    {
        var entry = new WledEntry(_wled.Host, null, null, 0);
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([entry]);
        _provider.Load([entry]);
        await _lighting.DiscoverAsync(Ct);
        await Eventually.TrueAsync(() => _provider.Entries.Single().Id == DeviceId);
        var host = new EngineHost(_store, _lighting, saveDelay: TimeSpan.FromHours(1), wled: _provider);

        await host.StartAsync(Ct);
        host.Dispose();

        Assert.Equal([new WledEntry(_wled.Host, DeviceId, "WLED-Bureau", 120)], _store.Settings.ReadWledDevices());
        Assert.Equal(1, _store.SaveCount);
    }

    // The first LED of a DNRGB packet: after the protocol, the timeout and the start index.
    private static RgbColor FirstColor(byte[] packet) => new(packet[4], packet[5], packet[6]);
}
