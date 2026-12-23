using BuurmansRgb.Contracts;
using BuurmansRgb.Engine.Ipc;
using BuurmansRgb.Providers.Wled;
using BuurmansRgb.Providers.Wled.Testing;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Engine.Tests;

// The WLEDs of Apparaten through the api, against a WLED on the loopback.
public sealed class EngineApiWledTests : IDisposable
{
    private const string DeviceId = "wled:a842e3010203";

    private readonly EngineApiParts _parts = new();
    private readonly FakeWled _wled = FakeWled.Start();
    private readonly WledDeviceProvider _provider = TestWledProviders.Create(new FakeTimeProvider());

    public void Dispose()
    {
        _parts.Dispose();
        _provider.Dispose();
        _wled.Dispose();
    }

    [Fact]
    public async Task TryWledAsync_WhenAWledAnswers_GivesItsNameAndLedCountWithoutAddingIt()
    {
        using var api = CreateApi();

        var result = await api.TryWledAsync(_wled.Host, Ct);

        Assert.Equal(new WledProbeResult(WledProbeOutcome.Found, "WLED-Bureau", 120), result);
        Assert.Empty(await api.GetWledDevicesAsync(Ct));
    }

    [Fact]
    public async Task AddWledAsync_WhenAWledAnswers_ListsItAndRaisesWledDevicesChanged()
    {
        using var api = CreateApi();
        var changed = 0;
        api.WledDevicesChanged += (_, _) => Interlocked.Increment(ref changed);

        var result = await api.AddWledAsync(_wled.Host, Ct);

        Assert.Equal(new WledProbeResult(WledProbeOutcome.Added, "WLED-Bureau", 120), result);
        Assert.Equal([new WledDeviceInfo(_wled.Host, DeviceId, "WLED-Bureau", 120, true)], await api.GetWledDevicesAsync(Ct));
        Assert.True(changed > 0);
    }

    [Fact]
    public async Task AddWledAsync_WhenNothingAnswers_GivesUnreachable()
    {
        _wled.IsReachable = false;
        using var api = CreateApi();

        var result = await api.AddWledAsync(_wled.Host, Ct);

        Assert.Equal(new WledProbeResult(WledProbeOutcome.Unreachable), result);
        Assert.Empty(await api.GetWledDevicesAsync(Ct));
    }

    [Fact]
    public async Task RemoveWledAsync_ByItsDeviceId_TakesItFromTheList()
    {
        using var api = CreateApi();
        await api.AddWledAsync(_wled.Host, Ct);

        await api.RemoveWledAsync(DeviceId, Ct);

        Assert.Empty(await api.GetWledDevicesAsync(Ct));
    }

    [Fact]
    public async Task GetWledDevicesAsync_WhenAWledDoesNotAnswer_ListsItAsNotReachable()
    {
        _provider.Load([new WledEntry(_wled.Host, DeviceId, "WLED-Bureau", 120)]);
        using var api = CreateApi();

        var wleds = await api.GetWledDevicesAsync(Ct);

        Assert.Equal([new WledDeviceInfo(_wled.Host, DeviceId, "WLED-Bureau", 120, false)], wleds);
    }

    [Fact]
    public async Task WledCalls_WithoutTheProvider_ListNoneAndAddNone()
    {
        using var api = new EngineApi(_parts.Services);

        Assert.Empty(await api.GetWledDevicesAsync(Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => api.AddWledAsync(_wled.Host, Ct));
        await api.RemoveWledAsync(DeviceId, Ct);
    }

    private EngineApi CreateApi() => new(_parts.Services with { Wled = _provider });
}
