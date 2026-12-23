using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Ipc;

namespace BuurmansRgb.Engine.Tests;

// The screen effect through the api, on the simulated devices: one of them is a WLED.
public sealed class EngineApiScreenTests : IAsyncLifetime
{
    private const string WledId = "simulated-wled";

    private readonly EngineApiParts _parts = new();
    private readonly FakeScreenFrameSource _screens = new();
    private readonly EngineApi _api;

    public EngineApiScreenTests()
    {
        _api = new EngineApi(_parts.Services with { ScreenFrames = _screens });
    }

    public async ValueTask InitializeAsync() => await _parts.Lighting.DiscoverAsync(Ct);

    public ValueTask DisposeAsync()
    {
        _api.Dispose();
        _parts.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task SetEffectAsync_ScreenForAWled_SetsIt()
    {
        await _api.SetEffectAsync(WledId, EffectIds.Screen, Ct);

        Assert.Equal(EffectIds.Screen, (await _api.GetLightingAsync(WledId, Ct)).EffectId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("simulated-keyboard")]
    public async Task SetEffectAsync_ScreenForAnotherDeviceOrAll_IsRefused(string? deviceId)
    {
        var before = await _api.GetLightingAsync(deviceId, Ct);

        await Assert.ThrowsAsync<ArgumentException>(() => _api.SetEffectAsync(deviceId, EffectIds.Screen, Ct));

        Assert.Equal(before.EffectId, (await _api.GetLightingAsync(deviceId, Ct)).EffectId);
    }

    [Fact]
    public async Task SetScreenLayoutAsync_ValidLayout_ComesBackWithTheLighting()
    {
        var layout = new ScreenLayout { MonitorId = "right", MonitorName = "Rechts", Leds = new ScreenLedCounts(30, 17, 26, 17), BottomGap = 4 };

        await _api.SetScreenLayoutAsync(WledId, layout, Ct);

        var lighting = await _api.GetLightingAsync(WledId, Ct);
        Assert.Equal(layout, lighting.Screen);
        Assert.NotEqual(EffectIds.Screen, lighting.EffectId);
    }

    [Fact]
    public async Task SetScreenLayoutAsync_InvalidLayout_IsRefused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _api.SetScreenLayoutAsync(WledId, new ScreenLayout { Depth = 0 }, Ct));

        Assert.Null((await _api.GetLightingAsync(WledId, Ct)).Screen);
    }

    [Fact]
    public async Task LoadProfileAsync_SceneWithTheScreen_BringsTheEffectAndTheLayoutBack()
    {
        // Arrange
        var layout = new ScreenLayout { MonitorId = "right", MonitorName = "Rechts", Leds = new ScreenLedCounts(30, 17, 26, 17), BottomGap = 4 };
        await _api.SetScreenLayoutAsync(WledId, layout, Ct);
        await _api.SetEffectAsync(WledId, EffectIds.Screen, Ct);
        await _api.SaveProfileAsync("Film", Ct);
        await _api.SetEffectAsync(WledId, EffectIds.Rainbow, Ct);
        await _api.SetScreenLayoutAsync(WledId, ScreenLayout.Default, Ct);

        // Act
        await _api.LoadProfileAsync("Film", Ct);

        // Assert
        var lighting = await _api.GetLightingAsync(WledId, Ct);
        Assert.Equal(EffectIds.Screen, lighting.EffectId);
        Assert.Equal(layout, lighting.Screen);
    }

    [Fact]
    public async Task ScreenMonitorsChanged_WhenAMonitorGoes_IsRaisedWithTheNewList()
    {
        var changed = 0;
        _api.ScreenMonitorsChanged += (_, _) => changed++;
        ScreenMonitor[] left = [new("left", "Links", true)];

        _screens.SetMonitors(left);

        Assert.Equal(1, changed);
        Assert.Equal(left, await _api.GetScreenMonitorsAsync(Ct));
    }

    [Fact]
    public async Task GetScreenMonitorsAsync_WithoutACapture_IsEmpty()
    {
        using var api = new EngineApi(_parts.Services);

        Assert.Empty(await api.GetScreenMonitorsAsync(Ct));
    }
}
