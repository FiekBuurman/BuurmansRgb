using System.Diagnostics;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Engine.Settings;
using BuurmansRgb.Providers.Wled;
using BuurmansRgb.Providers.Wled.Testing;
using BuurmansRgb.Tests;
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

    // The median of a few changes, so one hiccup of a busy pc does not decide.
    [Fact]
    public async Task SetLighting_WhenTheScreenLayoutChanges_ShowsItOnTheStripWithin100Milliseconds()
    {
        // Arrange
        const int changes = 9;
        var screens = new FakeScreenFrameSource();
        screens.Show("left", 16, 9, (x, _) => x < 8 ? Red : Blue);
        using var lighting = new LightingController([_provider], screenFrames: screens);
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([new WledEntry(_wled.Host, null, null, 0)]);
        using var host = new EngineHost(_store, lighting, wled: _provider);
        await host.StartAsync(Ct);
        await Eventually.TrueAsync(() => lighting.Devices.Any(device => device.Id == DeviceId));
        var onTheLeft = new ScreenLayout { Leds = new(0, 0, 0, Left: 120) };
        var onTheRight = onTheLeft with { Leds = new(0, Right: 120, 0, 0) };
        await ShowAsync(onTheLeft, Red);
        var delays = new List<TimeSpan>();

        // Act
        for (var change = 0; change < changes; change++)
        {
            _wled.ClearPackets();
            var started = Stopwatch.GetTimestamp();
            lighting.SetLighting(DeviceId, settings => settings with { Screen = onTheRight });
            await Eventually.TrueAsync(() => _wled.Packets.Any(packet => FirstColor(packet).B > 0));
            delays.Add(Stopwatch.GetElapsedTime(started));
            await ShowAsync(onTheLeft, Red);
        }

        // Assert
        Assert.InRange(delays.Order().ElementAt(changes / 2), TimeSpan.Zero, TimeSpan.FromMilliseconds(100));

        async Task ShowAsync(ScreenLayout layout, RgbColor color)
        {
            lighting.SetLighting(DeviceId, settings => settings with { EffectId = EffectIds.Screen, Screen = layout });
            await Eventually.TrueAsync(() => _wled.Packets.Count > 0 && FirstColor(_wled.Packets[^1]) == color);
        }
    }

    [Fact]
    public async Task SetLighting_WhenTheScreenLayoutChangesManyTimes_SavesOnlyTheLast()
    {
        // Arrange
        _store.Settings = EngineSettings.CreateDefault().WithWledDevices([new WledEntry(_wled.Host, null, null, 0)]);
        var host = new EngineHost(_store, _lighting, saveDelay: TimeSpan.FromHours(1), wled: _provider);
        await host.StartAsync(Ct);
        await Eventually.TrueAsync(() => _lighting.Devices.Any(device => device.Id == DeviceId));

        // Act
        for (var depth = ScreenLayout.MinDepth; depth <= ScreenLayout.MaxDepth; depth++)
        {
            var layout = new ScreenLayout { Depth = depth };
            _lighting.SetLighting(DeviceId, settings => settings with { Screen = layout });
        }

        host.Dispose();

        // Assert
        Assert.Equal(1, _store.SaveCount);
        Assert.Equal(ScreenLayout.MaxDepth, _store.Settings.Devices![DeviceId]!.Screen!.Depth);
    }

    // The first LED of a DNRGB packet: after the protocol, the timeout and the start index.
    private static RgbColor FirstColor(byte[] packet) => new(packet[4], packet[5], packet[6]);
}
