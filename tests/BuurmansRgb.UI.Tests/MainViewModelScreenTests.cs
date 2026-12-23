using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;
using StreamJsonRpc;

namespace BuurmansRgb.UI.Tests;

// Scherm on Kleur: the tile for a WLED only, and the choice of the monitor. The texts are spelled
// out, so a change to them is a choice.
public sealed class MainViewModelScreenTests
{
    private const string WledId = "wled:192.168.1.50";
    private const string OtherWledId = "wled:192.168.1.51";

    private static readonly DeviceInfo Wled = TestDevices.Create(WledId, "WLED-Bureau", DeviceType.LedStrip, 120) with { IsWled = true };
    private static readonly DeviceInfo OtherWled = TestDevices.Create(OtherWledId, "WLED-Kast", DeviceType.LedStrip, 60) with { IsWled = true };
    private static readonly DeviceInfo Fan = TestDevices.Create("fan", "Fan", DeviceType.Fan, 2);
    private static readonly ScreenMonitor Left = new("left", "Dell", IsMain: true);
    private static readonly ScreenMonitor Right = new("right", "LG", IsMain: false);
    private static readonly ScreenLayout OnTheRight = new() { MonitorId = "right", MonitorName = "LG", Depth = 25, Smoothing = 400 };
    private static readonly ScreenLayout OnTheLeft = new() { MonitorId = "left", MonitorName = "Dell", Leds = new(20, 10, 20, 10) };

    private readonly FakeEngineConnector _connector = new();
    private readonly FakeMonitorNumbers _numbers = new();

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
        Assert.Equal(["Hoofdmonitor (1. Dell)", "1. Dell", "2. LG"], viewModel.Screen.Monitors.Select(monitor => monitor.DisplayName));
        Assert.Equal("2. LG", viewModel.Screen.SelectedMonitor?.DisplayName);
        Assert.False(viewModel.Screen.HasMissingMonitor);
    }

    [Fact]
    public async Task ColorCard_WhenTheWledHasNoLayout_FollowsTheMainMonitor()
    {
        using var viewModel = await ConnectAsync();

        Choose(viewModel, WledId);

        Assert.Equal("Hoofdmonitor (1. Dell)", viewModel.Screen.SelectedMonitor?.DisplayName);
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

    // Holding + or dragging the slider: the call queue sends the newest one, so no change is lost.
    [Fact]
    public async Task Editor_WhenChangedFasterThanTheEngineAnswers_SendsTheLastLayout()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        var editor = viewModel.Screen.Editor;
        var top = editor.Top.Count;
        var gate = new TaskCompletionSource();
        Api.SetGate = gate.Task;

        for (var step = 0; step < 20; step++)
        {
            editor.Top.IncreaseCommand.Execute(null);
        }

        editor.Depth = 30;
        gate.SetResult();

        var sent = Api.ScreenLayouts[WledId];
        Assert.Equal(top + 20, sent.Leds?.Top);
        Assert.Equal(30, sent.Depth);
        Assert.Equal("right", sent.MonitorId);
        Assert.True(Api.Calls.Count(call => call == $"screen {WledId}") <= 2);
    }

    [Fact]
    public async Task SelectedMonitor_WhenChosenAfterAnEdit_KeepsTheEdit()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        viewModel.Screen.Editor.StartsTopRight = true;

        viewModel.Screen.SelectedMonitor = viewModel.Screen.Monitors.Single(monitor => monitor.Id == "left");

        Assert.Equal(ScreenCorner.TopRight, Api.ScreenLayouts[WledId].StartCorner);
    }

    [Fact]
    public async Task Editor_WhenTheWledGetsAnotherNumberOfLeds_KeepsTheLayoutAndSaysWhatIsLeft()
    {
        var layout = OnTheRight with { Leds = new(40, 20, 40, 20) };
        using var viewModel = await ConnectAsync(layout);
        Choose(viewModel, WledId);
        Assert.Equal("Alle 120 LED's zijn ingedeeld.", viewModel.Screen.Editor.AssignmentText);

        Api.Devices = [Wled with { LedCount = 126 }, Fan];
        Api.RaiseDevicesChanged();

        Assert.Equal("Nog 6 LED's niet ingedeeld.", viewModel.Screen.Editor.AssignmentText);
        Assert.Equal(layout, viewModel.Screen.Editor.Layout);
        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task Editor_WhenTheWledDropsOut_HidesAndSendsNothingMore()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        viewModel.Screen.Editor.Depth = 12;

        Api.Devices = [Fan];
        Api.RaiseDevicesChanged();
        viewModel.Screen.Editor.Depth = 13;
        viewModel.Screen.Editor.ShowFirstLedCommand.Execute(null);

        Assert.False(viewModel.ShowsScreenCard);
        Assert.Equal(12, Api.ScreenLayouts[WledId].Depth);
        Assert.DoesNotContain($"first-led {WledId}", Api.Calls);
    }

    // The WLED is gone in the engine before the app heard so.
    [Fact]
    public async Task Editor_WhenTheEngineRejectsAChange_KeepsWorkingForTheNextOne()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        Api.FailOnce = ($"screen {WledId}", new RemoteInvocationException("Unknown device", 0, errorData: null));

        viewModel.Screen.Editor.Depth = 12;
        viewModel.Screen.Editor.Depth = 13;

        Assert.Equal(13, Api.ScreenLayouts[WledId].Depth);
        Assert.True(viewModel.IsConnected);
    }

    [Fact]
    public async Task ShowFirstLed_WhenTheEngineIsPaused_CannotBeUsed()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        var command = viewModel.Screen.Editor.ShowFirstLedCommand;
        Assert.True(command.CanExecute(null));

        Api.RaisePause(PauseReasons.Manual);
        Assert.False(command.CanExecute(null));

        Api.RaisePause(PauseReasons.None);
        Assert.True(command.CanExecute(null));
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
    public async Task Editor_WhenChangedBeforeTheNextWledIsShown_SendsNothingAndShowsThatWled()
    {
        // Arrange
        using var viewModel = await ConnectWithTwoWledsAsync();
        Choose(viewModel, WledId);
        var slowAnswer = new TaskCompletionSource();
        Api.LightingGate = slowAnswer.Task;
        Choose(viewModel, OtherWledId);

        // Act
        viewModel.Screen.Editor.Top.IncreaseCommand.Execute(null);
        viewModel.Screen.SelectedMonitor = viewModel.Screen.Monitors.Single(monitor => monitor.Id == ScreenMonitor.MainId);
        slowAnswer.SetResult();

        // Assert
        await Eventually.TrueAsync(() => viewModel.Screen.Editor.Layout == OnTheLeft);
        Assert.Empty(Api.ScreenLayouts);
        Assert.Equal("1. Dell", viewModel.Screen.SelectedMonitor?.DisplayName);
    }

    [Fact]
    public async Task Editor_WhenTheNextWledCouldNotBeRead_SendsNothingAndReadsItAgain()
    {
        // Arrange
        using var viewModel = await ConnectWithTwoWledsAsync();
        Choose(viewModel, WledId);
        Api.LightingGate = Task.FromException(new RemoteInvocationException("Busy", 0, errorData: null));
        Choose(viewModel, OtherWledId);
        Api.LightingGate = null;

        // Act
        viewModel.Screen.Editor.Top.IncreaseCommand.Execute(null);

        // Assert
        await Eventually.TrueAsync(() => viewModel.Screen.Editor.Layout == OnTheLeft);
        Assert.Empty(Api.ScreenLayouts);

        viewModel.Screen.Editor.Depth = 30;
        Assert.Equal(OnTheLeft with { Depth = 30 }, Api.ScreenLayouts[OtherWledId]);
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
        Assert.Equal("2. LG", viewModel.Screen.SelectedMonitor?.DisplayName);
    }

    [Fact]
    public async Task ShowMonitorNumbers_WhenTheMonitorsChange_ShowsTheNumbersOfTheChoice()
    {
        using var viewModel = await ConnectAsync(OnTheRight);
        Choose(viewModel, WledId);
        viewModel.Screen.ShowMonitorNumbersCommand.Execute(null);

        Api.ScreenMonitors = [Right with { IsMain = true }, Left with { IsMain = false }];
        Api.RaiseScreenMonitorsChanged();
        viewModel.Screen.ShowMonitorNumbersCommand.Execute(null);

        Assert.Equal([["left", "right"], ["right", "left"]], _numbers.Shown);
        Assert.Equal(["Hoofdmonitor (1. LG)", "1. LG", "2. Dell"], viewModel.Screen.Monitors.Select(monitor => monitor.DisplayName));
        Assert.Equal("1. LG", viewModel.Screen.SelectedMonitor?.DisplayName);
        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task ShowMonitorNumbers_WhenThereIsNoMonitor_CannotBeUsed()
    {
        using var viewModel = await ConnectAsync(OnTheRight, []);
        Assert.False(viewModel.Screen.ShowMonitorNumbersCommand.CanExecute(null));

        Api.ScreenMonitors = [Left];
        Api.RaiseScreenMonitorsChanged();

        Assert.True(viewModel.Screen.ShowMonitorNumbersCommand.CanExecute(null));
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

    private Task<MainViewModel> ConnectWithTwoWledsAsync() =>
        ConnectedViewModel.CreateAsync(
            api =>
            {
                api.Devices = [Wled, OtherWled];
                api.Effects = [EffectIds.Static, EffectIds.Screen];
                api.ScreenMonitors = [Left, Right];
                api.Lighting[WledId] = new LightingInfo(Red, 1, EffectIds.Screen, Screen: OnTheRight);
                api.Lighting[OtherWledId] = new LightingInfo(Red, 1, EffectIds.Screen, Screen: OnTheLeft);
            },
            _connector,
            monitorNumbers: _numbers);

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
            _connector,
            monitorNumbers: _numbers);
}
