using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Tests;

// Scherm on Kleur: the tile for a WLED only, and the choice of the monitor. The texts are spelled
// out, so a change to them is a choice.
public sealed class MainViewModelScreenTests
{
    private const string WledId = "wled:192.168.1.50";

    private static readonly DeviceInfo Wled = TestDevices.Create(WledId, "WLED-Bureau", DeviceType.LedStrip, 120) with { IsWled = true };
    private static readonly DeviceInfo Fan = TestDevices.Create("fan", "Fan", DeviceType.Fan, 2);
    private static readonly ScreenMonitor Left = new("left", "Dell", IsMain: true);
    private static readonly ScreenMonitor Right = new("right", "LG", IsMain: false);
    private static readonly ScreenLayout OnTheRight = new() { MonitorId = "right", MonitorName = "LG", Depth = 25, Smoothing = 400 };

    private readonly FakeEngineConnector _connector = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Fact]
    public async Task Tiles_WhenAWledIsChosen_HaveScherm()
    {
        using var viewModel = await ConnectAsync();

        Choose(viewModel, WledId);

        Assert.Contains(viewModel.EffectTiles.Tiles, IsScreen);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fan")]
    public async Task Tiles_WhenNoWledIsChosen_HaveNoScherm(string? deviceId)
    {
        using var viewModel = await ConnectAsync();
        Choose(viewModel, WledId);

        Choose(viewModel, deviceId);

        Assert.DoesNotContain(viewModel.EffectTiles.Tiles, IsScreen);
    }

    [Fact]
    public async Task ColorCard_WhenTheWledShowsScherm_IsTheMonitorChoice()
    {
        using var viewModel = await ConnectAsync(OnTheRight);

        Choose(viewModel, WledId);

        Assert.Equal(ColorCardContent.Screen, viewModel.ColorCard);
        Assert.Equal("Welke monitor", viewModel.ColorCardHeader);
        Assert.True(viewModel.ShowsScreenCard);
        Assert.False(viewModel.ShowsMixer);
        Assert.Equal(["Hoofdmonitor (Dell)", "Dell", "LG"], viewModel.Screen.Monitors.Select(monitor => monitor.DisplayName));
        Assert.Equal("LG", viewModel.Screen.SelectedMonitor?.DisplayName);
        Assert.False(viewModel.Screen.HasMissingMonitor);
    }

    [Fact]
    public async Task ColorCard_WhenTheWledHasNoLayout_FollowsTheMainMonitor()
    {
        using var viewModel = await ConnectAsync();

        Choose(viewModel, WledId);

        Assert.Equal("Hoofdmonitor (Dell)", viewModel.Screen.SelectedMonitor?.DisplayName);
    }

    [Fact]
    public async Task SelectedMonitor_WhenChosen_SendsItAndKeepsTheRestOfTheLayout()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);

        viewModel.Screen.SelectedMonitor = viewModel.Screen.Monitors.Single(monitor => monitor.Id == "left");

        Assert.Equal(OnTheRight with { MonitorId = "left", MonitorName = "Dell" }, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task SelectedMonitor_WhenTheMainMonitorIsChosen_SendsNoName()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);

        viewModel.Screen.SelectedMonitor = viewModel.Screen.Monitors.Single(monitor => monitor.Id == ScreenMonitor.MainId);

        Assert.Equal(OnTheRight with { MonitorId = ScreenMonitor.MainId, MonitorName = null }, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task SelectedDevice_WhenItChanges_SendsNoLayout()
    {
        using var viewModel = await ConnectAsync(OnTheRight);

        Choose(viewModel, WledId);
        Choose(viewModel, "fan");
        Choose(viewModel, WledId);

        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task MissingMonitor_WhenTheChosenMonitorIsGone_IsNamedAndStaysChosen()
    {
        using var viewModel = await ConnectAsync(OnTheRight, [Left]);

        Choose(viewModel, WledId);

        Assert.Equal("Monitor 'LG' niet gevonden. De strip blijft zwart tot de monitor terug is.", viewModel.Screen.MissingMonitorText);
        Assert.Equal("LG", viewModel.Screen.SelectedMonitor?.DisplayName);
        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task ScreenMonitorsChanged_WhenTheMonitorComesBack_TakesTheMessageAway()
    {
        using var viewModel = await ConnectAsync(OnTheRight, [Left]);
        Choose(viewModel, WledId);

        Api.ScreenMonitors = [Left, Right];
        Api.RaiseScreenMonitorsChanged();

        Assert.False(viewModel.Screen.HasMissingMonitor);
        Assert.Equal("LG", viewModel.Screen.SelectedMonitor?.DisplayName);
    }

    // An engine from before Scherm: connecting still works, and no monitor is called missing.
    [Fact]
    public async Task Connect_WhenTheEngineDoesNotKnowScherm_NamesNoMissingMonitor()
    {
        using var viewModel = await ConnectedViewModel.CreateAsync(
            api =>
            {
                api.Devices = [Wled, Fan];
                api.KnowsScreen = false;
            },
            _connector);

        Choose(viewModel, WledId);

        Assert.DoesNotContain(viewModel.EffectTiles.Tiles, IsScreen);
        Assert.False(viewModel.Screen.HasMissingMonitor);
    }

    [Fact]
    public async Task Disconnect_WhenAMonitorWasMissing_TakesTheMessageAwayAndStopsFollowing()
    {
        using var viewModel = await ConnectAsync(OnTheRight, [Left]);
        Choose(viewModel, WledId);

        _connector.Connection.Disconnect();

        Assert.False(viewModel.Screen.HasMissingMonitor);
        Assert.False(Api.HasScreenMonitorsSubscribers);
    }

    private static bool IsScreen(EffectTileItem tile) => tile.Effect?.Id == EffectIds.Screen;

    private static void Choose(MainViewModel viewModel, string? deviceId) =>
        viewModel.SelectedDevice = viewModel.Devices.Single(device => device.DeviceId == deviceId);

    // With a layout the WLED shows Scherm.
    private Task<MainViewModel> ConnectAsync(ScreenLayout? layout = null, IReadOnlyList<ScreenMonitor>? monitors = null) =>
        ConnectedViewModel.CreateAsync(
            api =>
            {
                api.Devices = [Wled, Fan];
                api.Effects = [EffectIds.Static, EffectIds.Screen];
                api.ScreenMonitors = monitors ?? [Left, Right];
                if (layout is not null)
                {
                    api.Lighting[WledId] = new LightingInfo(Red, 1, EffectIds.Screen, Screen: layout);
                }
            },
            _connector);
}
