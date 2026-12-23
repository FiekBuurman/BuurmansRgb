using System.Diagnostics;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Ipc;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Engine.Profiles;
using BuurmansRgb.Providers.Simulated;
using StreamJsonRpc;

namespace BuurmansRgb.Engine.Tests;

public sealed class EngineIpcServerTests : IAsyncDisposable
{
    private const string Fan = "simulated-fan";

    private readonly string _pipeName = $"BuurmansRgb.Tests.{Guid.NewGuid():N}";
    private readonly EngineApiParts _parts = new();
    private readonly ZoneCounter _zoneCounter;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly List<EngineConnection> _clients = [];
    private readonly SemaphoreSlim _allClientsGone = new(0);
    private Task? _server;

    public EngineIpcServerTests()
    {
        _zoneCounter = new ZoneCounter(_parts.Lighting, _parts.ZoneLengths);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await _shutdown.CancelAsync();
        if (_server is not null)
        {
            await _server;
        }

        _shutdown.Dispose();
        _allClientsGone.Dispose();
        _zoneCounter.Dispose();
        _parts.Dispose();
    }

    [Fact]
    public async Task AllClientsGone_RunsOnlyAfterTheLastClientLeaves()
    {
        var first = await StartAndConnectAsync();
        var second = await ConnectAsync();
        await second.Api.GetDevicesAsync(Ct);

        await DisconnectAsync(first);
        Assert.False(await _allClientsGone.WaitAsync(200, Ct));

        await DisconnectAsync(second);
        Assert.True(await _allClientsGone.WaitAsync(TestTimeouts.Short, Ct));
    }

    [Fact]
    public async Task GetDevicesAsync_ListsSimulatedDevices()
    {
        var client = await StartAndConnectAsync();

        var devices = await client.Api.GetDevicesAsync(Ct);

        Assert.Equal(
            [("simulated-strip", 30), (Fan, 12), ("simulated-keyboard", 104), ("simulated-motherboard", 7), ("simulated-ram-1", 8), ("simulated-ram-2", 8), ("simulated-gpu", 13),
                ("simulated-fan-dual", 20), ("simulated-argb", 20), ("simulated-case", 10), ("simulated-mouse", 12), ("simulated-headset", 2),
                ("simulated-wled", 100)],
            devices.Select(device => (device.Id, device.LedCount)));
        Assert.NotNull(devices.Single(device => device.Id == "simulated-keyboard").Zones[0].Matrix);
        Assert.All(devices, device => Assert.Equal(DeviceSource.Simulated, device.Source));
        Assert.Equal(["simulated-wled"], devices.Where(device => device.IsWled).Select(device => device.Id));
    }

    [Fact]
    public async Task SetColorAsync_FrameReachesClientWithin100Milliseconds()
    {
        var client = await StartAndConnectAsync();
        var frames = new FrameCollector(client.Api);
        await client.Api.SetColorAsync(null, RgbColor.White, Ct);
        await frames.WaitForAsync(RgbColor.White);

        // The fastest of a few round trips, so one hiccup on a busy machine does not fail the
        // test while a slow pipe still does.
        List<long> timings = [];
        foreach (var color in new[] { Orange, RgbColor.White, Orange, RgbColor.White, Orange })
        {
            var stopwatch = Stopwatch.StartNew();
            await client.Api.SetColorAsync(null, color, Ct);
            await frames.WaitForAsync(color);
            timings.Add(stopwatch.ElapsedMilliseconds);
        }

        Assert.True(timings.Min() < 100, $"The frames took {string.Join(", ", timings)} ms.");
    }

    [Fact]
    public async Task SetColorAsync_ForOneDevice_ChangesOnlyThatDevice()
    {
        var client = await StartAndConnectAsync();

        await client.Api.SetColorAsync(Fan, Orange, Ct);

        Assert.Equal(Orange, (await client.Api.GetLightingAsync(Fan, Ct)).Color);
        Assert.Equal(RgbColor.White, (await client.Api.GetLightingAsync(null, Ct)).Color);
        var frame = await client.Api.GetFrameAsync(Ct);
        Assert.All(frame.Devices.Single(device => device.DeviceId == Fan).ToColors(), led => Assert.Equal(Orange, led));
    }

    [Fact]
    public async Task SetBrightnessAsync_ScalesTheRenderedColor()
    {
        var client = await StartAndConnectAsync();

        await client.Api.SetBrightnessAsync(null, 0.5, Ct);

        var frame = await client.Api.GetFrameAsync(Ct);
        Assert.All(frame.Devices.SelectMany(device => device.ToColors()), led => Assert.Equal(RgbColor.White.Scale(0.5), led));
        Assert.Equal(0.5, (await client.Api.GetLightingAsync(null, Ct)).Brightness);
    }

    // Only the mapping to the wire: the range itself is tested in EngineApiTests and
    // LightingControllerValidationTests.
    [Fact]
    public async Task ArgumentError_ReachesTheUiAsRemoteInvocationException()
    {
        var client = await StartAndConnectAsync();

        await Assert.ThrowsAsync<RemoteInvocationException>(
            () => client.Api.SetBrightnessAsync(null, 1.1, Ct));
    }

    [Fact]
    public async Task SetEffectAsync_KnownEffect_IsStored()
    {
        var client = await StartAndConnectAsync();

        await client.Api.SetEffectAsync(Fan, EffectIds.Rainbow, Ct);

        Assert.Equal(EffectCatalog.Ids, await client.Api.GetEffectsAsync(Ct));
        Assert.Equal(EffectIds.Rainbow, (await client.Api.GetLightingAsync(Fan, Ct)).EffectId);
    }

    [Fact]
    public async Task SetEffectAsync_UnknownEffect_IsRejected()
    {
        var client = await StartAndConnectAsync();

        await Assert.ThrowsAsync<RemoteInvocationException>(
            () => client.Api.SetEffectAsync(null, "disco", Ct));
    }

    [Fact]
    public async Task SetColorAsync_UnknownDevice_IsRejected()
    {
        var client = await StartAndConnectAsync();

        await Assert.ThrowsAsync<RemoteInvocationException>(
            () => client.Api.SetColorAsync("missing", Orange, Ct));
    }

    [Fact]
    public async Task FlashDeviceAsync_FlashesOnlyThatDeviceAndKeepsItsLighting()
    {
        var client = await StartAndConnectAsync();
        await client.Api.SetColorAsync(null, Orange, Ct);
        var flashed = new TaskCompletionSource<LightingFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.FrameRendered += (_, frame) =>
        {
            if (frame.Devices.Single(device => device.DeviceId == Fan).ToColors().All(led => led == RgbColor.White))
            {
                flashed.TrySetResult(frame);
            }
        };

        await client.Api.FlashDeviceAsync(Fan, Ct);

        var frame = await flashed.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.All(frame.Devices.Where(device => device.DeviceId != Fan).SelectMany(device => device.ToColors()), led => Assert.Equal(Orange, led));
        Assert.Equal(Orange, (await client.Api.GetLightingAsync(Fan, Ct)).Color);
    }

    [Fact]
    public async Task FlashZoneAsync_FlashesOnlyThatZone()
    {
        const string dualFan = "simulated-fan-dual";
        var client = await StartAndConnectAsync();
        await client.Api.SetColorAsync(null, Orange, Ct);
        var flashed = new TaskCompletionSource<RgbColor[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.FrameRendered += (_, frame) =>
        {
            var leds = frame.Devices.Single(device => device.DeviceId == dualFan).ToColors();
            if (leds[0] == RgbColor.White)
            {
                flashed.TrySetResult(leds);
            }
        };

        await client.Api.FlashZoneAsync(dualFan, 0, Ct);

        var leds = await flashed.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.All(leds[..8], led => Assert.Equal(RgbColor.White, led));
        Assert.All(leds[8..], led => Assert.Equal(Orange, led));
    }

    [Fact]
    public async Task ShowFirstLedAsync_LightsOnlyTheFirstLedAndKeepsTheLighting()
    {
        var client = await StartAndConnectAsync();
        await client.Api.SetColorAsync(null, Orange, Ct);
        var shown = new TaskCompletionSource<RgbColor[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.FrameRendered += (_, frame) =>
        {
            var leds = frame.Devices.Single(device => device.DeviceId == Fan).ToColors();
            if (leds[0] == RgbColor.White)
            {
                shown.TrySetResult(leds);
            }
        };

        await client.Api.ShowFirstLedAsync(Fan, Ct);

        var leds = await shown.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.All(leds[1..], led => Assert.Equal(RgbColor.Black, led));
        Assert.Equal(Orange, (await client.Api.GetLightingAsync(Fan, Ct)).Color);
    }

    // The header of the simulated ARGB strip goes to its longest while it is counted, and the app
    // hears each LED; when the app goes, the header gets its own length back.
    [Fact]
    public async Task StartZoneCountAsync_CountsUntilTheAppGoes()
    {
        const string argb = "simulated-argb";
        var client = await StartAndConnectAsync();
        var counted = new TaskCompletionSource<ZoneCountInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.ZoneCountChanged += (_, count) =>
        {
            if (count.Led >= 3)
            {
                counted.TrySetResult(count);
            }
        };

        await client.Api.StartZoneCountAsync(argb, 0, ZoneCountInfo.MaxLedsPerSecond, Ct);

        var count = await counted.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.Equal((argb, 0, 60, ZoneCountInfo.MaxLedsPerSecond), (count.DeviceId, count.ZoneIndex, count.LedCount, count.LedsPerSecond));
        await Eventually.TrueAsync(() => ArgbHeader() == 60);

        await DisconnectAsync(client);

        await Eventually.TrueAsync(() => ArgbHeader() == 20 && !_parts.Lighting.CurrentZoneCount.IsCounting);

        int ArgbHeader() => _parts.Lighting.Devices.Single(device => device.Id == argb).Zones[0].LedCount;
    }

    // "Dit is de laatste": the length the user counted goes through ResizeZoneAsync and stays.
    [Fact]
    public async Task ResizeZoneAsync_WhileCounting_EndsTheCountWithThatLength()
    {
        const string argb = "simulated-argb";
        var client = await StartAndConnectAsync();
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.ZoneCountChanged += (_, count) =>
        {
            if (!count.IsCounting)
            {
                ended.TrySetResult();
            }
        };
        await client.Api.StartZoneCountAsync(argb, 0, 1, Ct);

        await client.Api.ResizeZoneAsync(argb, 0, 37, Ct);

        await ended.Task.WaitAsync(TestTimeouts.Short, Ct);
        await Eventually.TrueAsync(() => _parts.Lighting.Devices.Single(device => device.Id == argb).Zones[0].LedCount == 37);
        Assert.Equal(37, _parts.ZoneLengths.Lengths[argb]["ARGB 1"]);
    }

    [Fact]
    public async Task RescanDevicesAsync_WhileCounting_EndsTheCountWithTheOldLength()
    {
        const string argb = "simulated-argb";
        var client = await StartAndConnectAsync();
        await client.Api.StartZoneCountAsync(argb, 0, 1, Ct);
        await Eventually.TrueAsync(() => _parts.Lighting.Devices.Single(device => device.Id == argb).Zones[0].LedCount == 60);

        Assert.True(await client.Api.RescanDevicesAsync(Ct));

        Assert.False((await client.Api.GetZoneCountAsync(Ct)).IsCounting);
        await Eventually.TrueAsync(() => _parts.Lighting.Devices.Single(device => device.Id == argb).Zones[0].LedCount == 20);
    }

    // The engine sends DevicesChanged before the answer, over the same pipe, but the client raises
    // the event from the thread pool, so the app may handle it just after the answer.
    [Fact]
    public async Task RescanDevicesAsync_SimulatedDevices_IsTrueAndTheClientHearsOfIt()
    {
        var client = await StartAndConnectAsync();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.DevicesChanged += (_, _) => changed.TrySetResult();

        Assert.True(await client.Api.RescanDevicesAsync(Ct));

        await changed.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.Contains(await client.Api.GetDevicesAsync(Ct), device => device.Id == Fan);
    }

    // "Herstarten" from the settings app: the request reaches what the tray item does, and the
    // answer comes back before that gets anywhere.
    [Fact]
    public async Task RestartAsync_AsksTheEngineToRestart()
    {
        var restarts = 0;
        var client = await StartAndConnectAsync(restart: () => restarts++);

        await client.Api.RestartAsync(Ct);

        Assert.Equal(1, restarts);
    }

    // Flashing changes nothing, so a device that just went away is no error for the settings app.
    [Fact]
    public async Task FlashDeviceAsync_UnknownDevice_IsIgnored()
    {
        var client = await StartAndConnectAsync();
        var sequence = (await client.Api.GetFrameAsync(Ct)).Sequence;

        await client.Api.FlashDeviceAsync("missing", Ct);

        Assert.Equal(sequence, (await client.Api.GetFrameAsync(Ct)).Sequence);
    }

    [Fact]
    public async Task SetSimulatedDevicesAsync_HidesThemAndTheClientHearsOfIt()
    {
        var client = await StartAndConnectAsync();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.DevicesChanged += (_, _) => changed.TrySetResult();

        await client.Api.SetSimulatedDevicesAsync(SimulatedDevicesMode.Never, Ct);

        await changed.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.Equal(SimulatedDevicesMode.Never, await client.Api.GetSimulatedDevicesAsync(Ct));
        Assert.Empty(await client.Api.GetDevicesAsync(Ct));
    }

    [Fact]
    public async Task OpenRgbStatus_ReachesTheClient()
    {
        var client = await StartAndConnectAsync();
        var received = new TaskCompletionSource<ServerStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.OpenRgbStatusChanged += (_, status) => received.TrySetResult(status);
        Assert.Equal(ServerStatus.Connecting, await client.Api.GetOpenRgbStatusAsync(Ct));

        _parts.OpenRgb.Change(new ServerStatus(ServerState.Unreachable));

        Assert.Equal(new ServerStatus(ServerState.Unreachable), await received.Task.WaitAsync(TestTimeouts.Short, Ct));
    }

    // The settings app ends the pause from the tray menu while Windows was locked as well: the
    // pause because of the lock stays, and the app hears it.
    [Fact]
    public async Task ResumeEffectsAsync_EndsTheManualPauseAndTheClientHearsTheRest()
    {
        var client = await StartAndConnectAsync();
        _parts.Lighting.SetPaused(PauseReasons.Manual, true);
        _parts.Lighting.SetPaused(PauseReasons.Locked, true);
        Assert.Equal(PauseReasons.Manual | PauseReasons.Locked, await client.Api.GetPauseAsync(Ct));

        // The events of the pauses above may still be on their way, so this waits for the new one.
        var received = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.PauseChanged += (_, pause) =>
        {
            if (pause == PauseReasons.Locked)
            {
                received.TrySetResult();
            }
        };
        await client.Api.ResumeEffectsAsync(Ct);

        await received.Task.WaitAsync(TestTimeouts.Short, Ct);
        Assert.Equal(PauseReasons.Locked, _parts.Lighting.Pause);
    }

    [Fact]
    public async Task TwoClients_BothReceiveFrames()
    {
        var first = await StartAndConnectAsync();
        var second = await ConnectAsync();
        var firstFrames = new FrameCollector(first.Api);
        var secondFrames = new FrameCollector(second.Api);

        // Connecting returns once the pipe is open, before the engine made the API of that client.
        // A call waits for it, so the second client hears the frame of the new color as well.
        await second.Api.GetDevicesAsync(Ct);
        await first.Api.SetColorAsync(null, Orange, Ct);

        await firstFrames.WaitForAsync(Orange);
        await secondFrames.WaitForAsync(Orange);
    }

    [Fact]
    public async Task ClientDisconnects_ServerKeepsAcceptingAndStopsSendingToIt()
    {
        var first = await StartAndConnectAsync();
        await first.Api.GetDevicesAsync(Ct);
        await DisconnectAsync(first);

        var second = await ConnectAsync();
        var frames = new FrameCollector(second.Api);
        await second.Api.SetColorAsync(null, Orange, Ct);

        await frames.WaitForAsync(Orange);
    }

    [Fact]
    public async Task ProfileAutomation_IsSavedOverThePipeAndAnInvalidProgramIsRejected()
    {
        var client = await StartAndConnectAsync();
        await client.Api.SaveProfileAsync("Gamen", Ct);

        await client.Api.SetProfileAutomationAsync("Gamen", new SceneAutomation(new TimeOnly(20, 30), "eldenring"), Ct);

        Assert.Equal(new SceneAutomation(new TimeOnly(20, 30), "eldenring.exe"), await client.Api.GetProfileAutomationAsync("Gamen", Ct));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => client.Api.SetProfileAutomationAsync("Gamen", new SceneAutomation(Program: "game?.exe"), Ct));
        Assert.True(EngineRpc.IsRejectedByEngine(error));
    }

    [Fact]
    public async Task ProfileAutomation_MoreTimesAreSavedOverThePipeAndTooManyAreRejected()
    {
        var client = await StartAndConnectAsync();
        await client.Api.SaveProfileAsync("Ochtend", Ct);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Api.ProfilesChanged += (_, _) => changed.TrySetResult();

        await client.Api.SetProfileAutomationAsync("Ochtend", new SceneAutomation([new LoadTime(new TimeOnly(9, 0), WeekDays.Weekend), new LoadTime(new TimeOnly(7, 0), WeekDays.Workdays)]), Ct);

        Assert.Equal(
            new SceneAutomation([new LoadTime(new TimeOnly(7, 0), WeekDays.Workdays), new LoadTime(new TimeOnly(9, 0), WeekDays.Weekend)]),
            await client.Api.GetProfileAutomationAsync("Ochtend", Ct));
        await changed.Task.WaitAsync(TestTimeouts.Short, Ct);
        LoadTime[] tooMany = [.. Enumerable.Range(0, SceneAutomation.MaxTimes + 1).Select(hour => new LoadTime(new TimeOnly(hour, 0)))];
        var error = await Assert.ThrowsAnyAsync<Exception>(() => client.Api.SetProfileAutomationAsync("Ochtend", new SceneAutomation(tooMany), Ct));
        Assert.True(EngineRpc.IsRejectedByEngine(error));
    }

    [Fact]
    public async Task Cancelled_StopsListening()
    {
        await StartAndConnectAsync();

        await _shutdown.CancelAsync();
        await _server!.WaitAsync(TestTimeouts.Short, Ct);

        await Assert.ThrowsAsync<TimeoutException>(
            () => EngineConnection.ConnectAsync(_pipeName, TimeSpan.FromMilliseconds(200), Ct));
    }

    private async Task<EngineConnection> StartAndConnectAsync(Action? restart = null)
    {
        await _parts.Lighting.DiscoverAsync(Ct);
        _parts.Lighting.Apply(LightingStates.Uniform(DeviceLighting.Default));
        _server = new EngineIpcServer(_pipeName, () => new EngineApi(_parts.Services with { Profiles = new ProfileLibrary(new InMemoryProfileStore(), _parts.Lighting), ZoneCounter = _zoneCounter, Restart = restart }), () => _allClientsGone.Release()).RunAsync(_shutdown.Token);
        return await ConnectAsync();
    }

    private async Task DisconnectAsync(EngineConnection client)
    {
        _clients.Remove(client);
        client.Dispose();
    }

    private async Task<EngineConnection> ConnectAsync()
    {
        var client = await EngineConnection.ConnectAsync(_pipeName, TestTimeouts.Short, Ct);
        _clients.Add(client);
        return client;
    }

    // Remembers the latest frame: the frame for a change can arrive before the call returns.
    private sealed class FrameCollector
    {
        private readonly Lock _gate = new();
        private readonly List<(RgbColor Color, TaskCompletionSource Seen)> _waiters = [];
        private LightingFrame? _latest;

        public FrameCollector(IEngineApi api) => api.FrameRendered += OnFrame;

        public Task WaitForAsync(RgbColor color)
        {
            var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                if (_latest is not null && Shows(_latest, color))
                {
                    return Task.CompletedTask;
                }

                _waiters.Add((color, seen));
            }

            return seen.Task.WaitAsync(TestTimeouts.Short, Ct);
        }

        private static bool Shows(LightingFrame frame, RgbColor color) =>
            frame.Devices.All(device => device.ToColors().All(led => led == color));

        private void OnFrame(object? sender, LightingFrame frame)
        {
            lock (_gate)
            {
                _latest = frame;
                foreach (var (color, seen) in _waiters)
                {
                    if (Shows(frame, color))
                    {
                        seen.TrySetResult();
                    }
                }
            }
        }
    }
}
