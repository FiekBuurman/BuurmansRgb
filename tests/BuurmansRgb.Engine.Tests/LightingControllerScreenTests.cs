using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.Engine.Lighting;
using BuurmansRgb.Tests;
using Microsoft.Extensions.Time.Testing;
using static BuurmansRgb.Engine.Tests.LightingStates;

namespace BuurmansRgb.Engine.Tests;

public sealed class LightingControllerScreenTests : IDisposable
{
    private const string Desk = "desk";
    private const string Shelf = "shelf";
    private const string Fan = "fan";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeScreenFrameSource _screens = new();
    private readonly RecordingDeviceProvider _desk = new(Desk, isWled: true);
    private readonly RecordingDeviceProvider _shelf = new(Shelf, isWled: true);
    private readonly RecordingDeviceProvider _fan = new(Fan);
    private readonly LightingController _controller;

    public LightingControllerScreenTests() => _controller = new LightingController([_desk, _shelf, _fan], _time, _screens);

    public void Dispose() => _controller.Dispose();

    [Fact]
    public async Task Apply_WhenTwoWledsFollowTheirOwnMonitor_EachShowsThatMonitor()
    {
        _screens.Show("left", Red);
        _screens.Show("right", Blue);

        await StartAsync((Desk, Screen("left")), (Shelf, Screen("right")));
        PlayFor(TimeSpan.FromSeconds(1));

        Assert.Equal(["left", "right"], _screens.Followed);
        Assert.All(_desk.LastColors, color => Assert.Equal(Red, color));
        Assert.All(_shelf.LastColors, color => Assert.Equal(Blue, color));
    }

    [Fact]
    public async Task Apply_WhenTwoWledsFollowTheSameMonitor_FollowsItOnce()
    {
        await StartAsync((Desk, Screen("left")), (Shelf, Screen("left")));

        Assert.Equal(["left"], _screens.Followed);
    }

    [Fact]
    public async Task Apply_WithoutLayout_FollowsTheMainMonitor()
    {
        _screens.Show("left", Red);

        await StartAsync((Desk, Screen("left") with { Screen = null }));
        PlayFor(TimeSpan.FromSeconds(1));

        Assert.Equal([ScreenMonitor.MainId], _screens.Followed);
        Assert.All(_desk.LastColors, color => Assert.Equal(Red, color));
    }

    [Fact]
    public async Task Apply_WhenNoDeviceShowsTheScreen_FollowsNothing()
    {
        await StartAsync();

        Assert.Empty(_screens.Followed);
    }

    [Fact]
    public async Task Apply_WhenADeviceThatIsNoWledHasTheEffect_ShowsItsColorAndFollowsNothing()
    {
        _screens.Show("left", Red);

        await StartAsync((Fan, Screen("left") with { Color = Green }));

        Assert.Empty(_screens.Followed);
        Assert.All(_fan.LastColors, color => Assert.Equal(Green, color));
        Assert.False(_controller.IsAnimating);
    }

    [Fact]
    public async Task SetLighting_WhenTheLastDeviceTakesAnotherEffect_FollowsNothing()
    {
        await StartAsync((Desk, Screen("left")));

        _controller.SetLighting(Desk, lighting => lighting with { EffectId = EffectIds.Static });

        Assert.Empty(_screens.Followed);
    }

    [Fact]
    public async Task SetLighting_WhenTheDeviceIsTurnedOff_FollowsNothingUntilItIsOn()
    {
        await StartAsync((Desk, Screen("left")));

        _controller.SetLighting(Desk, lighting => lighting with { On = false });
        Assert.Empty(_screens.Followed);

        _controller.SetLighting(Desk, lighting => lighting with { On = true });
        Assert.Equal(["left"], _screens.Followed);
    }

    [Theory]
    [InlineData(PauseReasons.Manual)]
    [InlineData(PauseReasons.Locked)]
    [InlineData(PauseReasons.Asleep)]
    public async Task SetPaused_WhileTheScreenIsShown_FollowsNothingUntilTheEnd(PauseReasons reason)
    {
        await StartAsync((Desk, Screen("left")));

        _controller.SetPaused(reason, true);
        Assert.Empty(_screens.Followed);

        _controller.SetPaused(reason, false);
        Assert.Equal(["left"], _screens.Followed);
    }

    [Fact]
    public async Task Dispose_WhileTheScreenIsShown_FollowsNothing()
    {
        await StartAsync((Desk, Screen("left")));

        _controller.Dispose();

        Assert.Empty(_screens.Followed);
    }

    [Fact]
    public async Task FramesPerSecond_WhenItChanges_ReachesTheCapture()
    {
        await StartAsync((Desk, Screen("left")));

        _controller.FramesPerSecond = 60;

        Assert.Equal(60, _screens.FramesPerSecond);
    }

    [Theory]
    [InlineData("left")]
    [InlineData("right")]
    public async Task SetLighting_WhenTheLayoutChanges_GoesOnFromTheShownColors(string monitorId)
    {
        // Arrange
        _screens.Show("left", Red);
        await StartAsync((Desk, Screen("left")));
        PlayFor(TimeSpan.FromSeconds(1));

        // Act: the right monitor has no image yet.
        _controller.SetLighting(Desk, lighting => lighting with { Screen = new ScreenLayout { MonitorId = monitorId, Smoothing = 300 } });

        // Assert
        Assert.All(_desk.LastColors, color => Assert.Equal(Red, color));
        PlayFor(TimeSpan.FromSeconds(1));
        Assert.All(_desk.LastColors, color => Assert.Equal(Red, color));
    }

    [Fact]
    public async Task SetLighting_WhenTheBrightnessChanges_GoesOnFromTheShownColors()
    {
        _screens.Show("left", Red);
        await StartAsync((Desk, Screen("left")));
        PlayFor(TimeSpan.FromSeconds(1));

        _controller.SetLighting(Desk, lighting => lighting with { Brightness = 0.5 });

        Assert.All(_desk.LastColors, color => Assert.True(color.R > 0, "The strip went dark for a moment."));
    }

    [Fact]
    public async Task Speed_ForTheScreen_IsIgnored()
    {
        await StartAsync(
            (Desk, Screen("left") with { Speed = EffectSpeed.Max }),
            (Shelf, Screen("left") with { Speed = EffectSpeed.Min }));
        _screens.Show("left", Red);

        PlayFor(TimeSpan.FromMilliseconds(100));

        Assert.Equal(_shelf.LastColors, _desk.LastColors);
        Assert.InRange(_desk.LastColors[0].R, 1, 254);
    }

    [Fact]
    public async Task MonitorMissing_TurnsTheStripBlackAndItsReturnLightsItAgain()
    {
        _screens.Show("right", Red);
        await StartAsync((Desk, Screen("right")));
        PlayFor(TimeSpan.FromSeconds(1));
        var monitors = _screens.Monitors.ToArray();

        _screens.SetMonitors(monitors[0]);
        PlayFor(TimeSpan.FromSeconds(2));
        Assert.All(_desk.LastColors, color => Assert.Equal(RgbColor.Black, color));

        _screens.SetMonitors(monitors);
        PlayFor(TimeSpan.FromSeconds(2));
        Assert.All(_desk.LastColors, color => Assert.Equal(Red, color));
    }

    [Fact]
    public async Task Apply_WhenTheLayoutIsOutsideItsRange_Throws()
    {
        await StartAsync();

        Assert.Throws<ArgumentException>(() =>
            _controller.SetLighting(Desk, lighting => lighting with { Screen = new ScreenLayout { Depth = 0 } }));
    }

    private static DeviceLighting Screen(string monitorId) =>
        StaticLighting(Orange) with { EffectId = EffectIds.Screen, Screen = new ScreenLayout { MonitorId = monitorId } };

    private async Task StartAsync(params (string DeviceId, DeviceLighting Lighting)[] devices)
    {
        await _controller.DiscoverAsync(Ct);
        _controller.Apply(WithDevices(StaticLighting(Orange), devices.ToDictionary(device => device.DeviceId, device => device.Lighting)));
    }

    private void PlayFor(TimeSpan duration)
    {
        var frame = TimeSpan.FromSeconds(1.0 / LightingController.DefaultFramesPerSecond);
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += frame)
        {
            _time.Advance(frame);
        }
    }
}
