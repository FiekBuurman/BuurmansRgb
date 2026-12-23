using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Providers.Simulated;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Engine.Tests;

public sealed class LightingControllerFirstLedTests : IDisposable
{
    private const int LedCount = 3;

    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / LightingController.DefaultFramesPerSecond);
    private static readonly TimeSpan Duration = FirstLedFlash.FirstLedDuration + FirstLedFlash.WalkDuration(LedCount);
    private static readonly RgbColor[] OwnColors = [Orange, Orange, Orange];
    private static readonly RgbColor[] FirstLit = [RgbColor.White, RgbColor.Black, RgbColor.Black];
    private static readonly RgbColor[] SecondLit = [RgbColor.Black, RgbColor.White, RgbColor.Black];
    private static readonly RgbColor[] LastLit = [RgbColor.Black, RgbColor.Black, RgbColor.White];

    private readonly FakeTimeProvider _time = new();
    private readonly RecordingDeviceProvider _provider = new();
    private readonly LightingController _controller;

    public LightingControllerFirstLedTests() => _controller = new LightingController([_provider], _time);

    public void Dispose() => _controller.Dispose();

    [Fact]
    public async Task ShowFirstLed_LightsTheFirstLedAndThenWalksOverTheStrip()
    {
        await StartAsync();
        var step = FirstLedFlash.WalkDuration(LedCount) / LedCount;

        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);

        Assert.Equal(FirstLit, _provider.LastColors);
        AdvanceAndRender(FirstLedFlash.FirstLedDuration - Frame);
        Assert.Equal(FirstLit, _provider.LastColors);
        AdvanceAndRender(Frame + step + Frame);
        Assert.Equal(SecondLit, _provider.LastColors);
        AdvanceAndRender(step);
        Assert.Equal(LastLit, _provider.LastColors);
    }

    [Fact]
    public async Task ShowFirstLed_WhenOver_ShowsTheOwnColorsAndStopsByItself()
    {
        await StartAsync();
        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);

        _time.Advance(Duration + Frame + Frame);

        await Eventually.TrueAsync(() => !_controller.IsAnimating);
        Assert.Equal(OwnColors, _provider.LastColors);
    }

    [Fact]
    public async Task ShowFirstLed_ChangesNothingToSave()
    {
        await StartAsync();
        var before = _controller.State;
        var changed = 0;
        _controller.LightingChanged += (_, _) => changed++;

        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);
        AdvanceAndRender(Duration);

        Assert.Equal(0, changed);
        Assert.Equal(before.Global, _controller.State.Global);
        Assert.Empty(_controller.State.Devices);
    }

    [Fact]
    public async Task Flash_WhileTheFirstLedShows_ReplacesIt()
    {
        await StartAsync();
        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);

        _controller.Flash(RecordingDeviceProvider.DeviceId);

        Assert.All(_provider.LastColors, led => Assert.Equal(RgbColor.White, led));
        AdvanceAndRender(DeviceFlash.Duration);
        Assert.Equal(OwnColors, _provider.LastColors);
        Assert.False(_controller.IsAnimating);
    }

    [Fact]
    public async Task SetPaused_WhileTheFirstLedShows_GivesTheOwnColorsBack()
    {
        await StartAsync();
        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);

        _controller.SetPaused(PauseReasons.Manual, true);

        Assert.Equal(OwnColors, _provider.LastColors);
        Assert.False(_controller.IsAnimating);
    }

    [Fact]
    public async Task Dispose_WhileTheFirstLedShows_GivesTheOwnColorsBack()
    {
        await StartAsync();
        _controller.ShowFirstLed(RecordingDeviceProvider.DeviceId);

        _controller.Dispose();

        Assert.Equal(OwnColors, _provider.LastColors);
    }

    [Fact]
    public async Task ShowFirstLed_UnknownDevice_DoesNothing()
    {
        await StartAsync();

        _controller.ShowFirstLed("unknown");

        Assert.Equal(1, _provider.SetLedsCount);
        Assert.False(_controller.IsAnimating);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(240, 8)]
    [InlineData(1000, 12)]
    public void WalkDuration_StaysWithinItsBounds(int ledCount, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), FirstLedFlash.WalkDuration(ledCount));

    [Fact]
    public async Task RenderAnimationFrame_WhileTheFirstLedShows_AllocatesNothing()
    {
        var simulated = new SimulatedDeviceProvider();
        using var controller = new LightingController([simulated], new SteppingTimeProvider(Frame));
        await controller.DiscoverAsync(Ct);
        controller.Apply(LightingStates.Uniform(new DeviceLighting(Orange, 0.5, EffectIds.Static)));
        controller.Rendered += (_, _) => { };
        controller.ShowFirstLed("simulated-keyboard");
        controller.RenderAnimationFrame();

        var allocated = Allocations.During(() =>
        {
            for (var frame = 0; frame < 30; frame++)
            {
                controller.RenderAnimationFrame();
            }
        });

        Assert.Equal(0, allocated);
        Assert.True(controller.IsAnimating);
    }

    private async Task StartAsync()
    {
        await _controller.DiscoverAsync(Ct);
        _controller.Apply(LightingStates.Uniform(new DeviceLighting(Orange, 1.0, EffectIds.Static)));
    }

    private void AdvanceAndRender(TimeSpan time)
    {
        _time.Advance(time);
        _controller.RenderAnimationFrame();
    }
}
