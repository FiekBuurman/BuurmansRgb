using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Tests;

// The WLEDs on Apparaten: "WLED toevoegen", Weghalen and the grey cards of the WLEDs that do not
// answer, from connecting on. The texts are spelled out, so a change to them is a choice.
public sealed class MainViewModelWledTests
{
    private static readonly WledDeviceInfo Bureau = new("192.168.1.50", "wled:192.168.1.50", "WLED-Bureau", 120, true);
    private static readonly WledDeviceInfo Kast = new("wled-kast.local", null, "WLED-Kast", 0, false);

    private readonly FakeEngineConnector _connector = new();
    private readonly FakeDialogs _dialogs = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Fact]
    public async Task Connect_WhenAWledDoesNotAnswer_ShowsItAsUnreachable()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Bureau, Kast]);

        var unreachable = Assert.Single(viewModel.Wled.Unreachable);
        Assert.Equal(new UnreachableWledItem("wled-kast.local", "WLED-Kast"), unreachable);
        Assert.Equal("Niet bereikbaar · wled-kast.local", unreachable.Details);
        Assert.Equal("WLED-Kast weghalen", unreachable.RemoveAccessibleName);
        Assert.True(viewModel.Wled.HasUnreachable);
        Assert.True(Api.HasWledDevicesSubscribers);
    }

    // It is not one of the devices of the engine, so it has no lamp and counts not in "x van y aan".
    [Fact]
    public async Task Connect_WhenAWledDoesNotAnswer_HasNoLamp()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Kast]);

        Assert.Equal(["strip", "fan"], viewModel.Lamps.Lamps.Select(lamp => lamp.DeviceId));
        Assert.Equal("2 van 2 aan", viewModel.Lamps.Summary);
    }

    [Fact]
    public async Task Connect_WhenAllWledsAnswer_ShowsNoUnreachable()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Bureau]);

        Assert.Empty(viewModel.Wled.Unreachable);
        Assert.False(viewModel.Wled.HasUnreachable);
        Assert.True(viewModel.Wled.IsAvailable);
        Assert.True(viewModel.Wled.AddCommand.CanExecute(null));
    }

    // An engine from before WLED: the link stays away, and connecting still works.
    [Fact]
    public async Task Connect_WhenTheEngineDoesNotKnowWled_HidesWledToevoegen()
    {
        var viewModel = await ConnectAsync(api => api.KnowsWled = false);

        Assert.False(viewModel.Wled.IsAvailable);
        Assert.False(viewModel.Wled.AddCommand.CanExecute(null));
        Assert.Empty(viewModel.Wled.Unreachable);
    }

    [Fact]
    public async Task WledDevicesChanged_WhenAWledStopsAnswering_ShowsItAsUnreachable()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Bureau]);

        Api.WledDevices = [Bureau with { IsReachable = false }];
        Api.RaiseWledDevicesChanged();

        Assert.Equal("WLED-Bureau", Assert.Single(viewModel.Wled.Unreachable).Name);
        Assert.True(viewModel.Wled.HasUnreachable);
    }

    [Fact]
    public async Task Disconnect_WhenAWledDoesNotAnswer_ShowsNoneAndStopsFollowing()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Kast]);

        _connector.Connection.Disconnect();

        Assert.Empty(viewModel.Wled.Unreachable);
        Assert.False(viewModel.Wled.HasUnreachable);
        Assert.False(viewModel.Wled.IsAvailable);
        Assert.False(Api.HasWledDevicesSubscribers);
    }

    [Fact]
    public async Task Add_OpensTheWindowEmpty()
    {
        var viewModel = await ConnectAsync(_ => { });

        viewModel.Wled.AddCommand.Execute(null);

        var add = Assert.Single(_dialogs.AddWledShown);
        Assert.Equal(string.Empty, add.Address);
        Assert.False(add.HasMessage);
        Assert.False(add.AddCommand.CanExecute(null));
    }

    [Fact]
    public async Task Toevoegen_WhenAWledAnswers_AddsItWithItsNameAndLedCount()
    {
        var viewModel = await ConnectAsync(api => api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120));
        var add = OpenAdd(viewModel);
        add.Address = " 192.168.1.50 ";

        await add.AddCommand.ExecuteAsync(null);

        Assert.Contains("wled add 192.168.1.50", Api.Calls);
        Assert.Equal("WLED-Bureau, 120 LED's – erbij gezet.", add.Message);
        Assert.False(add.IsProblem);
        Assert.Equal(string.Empty, add.Address);
        var lamp = Assert.Single(viewModel.Lamps.Lamps, lamp => lamp.DeviceId == "wled:192.168.1.50");
        Assert.Equal("WLED", lamp.Device.Group);
        Assert.True(lamp.Device.CanRemove);
    }

    [Fact]
    public async Task Toevoegen_WhenTheWledWasThereAlready_SaysSoAndKeepsTheAddress()
    {
        var viewModel = await ConnectAsync(api =>
        {
            api.WledProbes["wled-bureau.local"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120);
            api.WledDevices = [Bureau with { Host = "wled-bureau.local" }];
        });
        var add = OpenAdd(viewModel);
        add.Address = "wled-bureau.local";

        await add.AddCommand.ExecuteAsync(null);

        Assert.Equal("WLED-Bureau stond er al.", add.Message);
        Assert.False(add.IsProblem);
        Assert.Equal("wled-bureau.local", add.Address);
    }

    [Theory]
    [InlineData(WledProbeOutcome.InvalidAddress, "Dat is geen adres. Typ een IP-adres, zoals 192.168.1.50, of een naam, zoals wled-bureau.local.")]
    [InlineData(WledProbeOutcome.NotWled, "Op dat adres antwoordt wel iets, maar het is geen WLED.")]
    [InlineData(WledProbeOutcome.Unreachable, "Op dat adres antwoordt niets. Staat de WLED aan en zit hij op hetzelfde netwerk als deze pc?")]
    public async Task Toevoegen_WhenNoWledIsAdded_SaysWhyAsAProblem(WledProbeOutcome outcome, string message)
    {
        var viewModel = await ConnectAsync(api => api.WledProbes["192.168.1.9"] = new(outcome));
        var add = OpenAdd(viewModel);
        add.Address = "192.168.1.9";

        await add.AddCommand.ExecuteAsync(null);

        Assert.Equal(message, add.Message);
        Assert.True(add.IsProblem);
        Assert.Equal("192.168.1.9", add.Address);
        Assert.Equal(["strip", "fan"], viewModel.Lamps.Lamps.Select(lamp => lamp.DeviceId));
    }

    [Fact]
    public async Task Toevoegen_WhenTheEngineFails_SaysToTryAgain()
    {
        var viewModel = await ConnectAsync(_ => { });
        var add = OpenAdd(viewModel);
        add.Address = "192.168.1.50";
        Api.SetException = new InvalidOperationException("Test failure.");

        await add.AddCommand.ExecuteAsync(null);

        Assert.Equal("Toevoegen lukte niet. Probeer het nog een keer.", add.Message);
        Assert.True(add.IsProblem);
        Assert.False(add.IsBusy);
    }

    [Fact]
    public async Task Toevoegen_WhileTheWledHasNotAnswered_SaysItLooksAndWaits()
    {
        var answer = new TaskCompletionSource();
        var viewModel = await ConnectAsync(api =>
        {
            api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120);
            api.WledProbeGate = answer.Task;
        });
        var add = OpenAdd(viewModel);
        add.Address = "192.168.1.50";

        var adding = add.AddCommand.ExecuteAsync(null);

        Assert.True(add.IsBusy);
        Assert.Equal("Even kijken of daar een WLED zit…", add.Message);
        Assert.False(add.IsProblem);
        Assert.False(add.AddCommand.CanExecute(null));
        answer.SetResult();
        await adding;
        Assert.False(add.IsBusy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Toevoegen_WhenTheAddressIsEmpty_CannotBeClicked(string address)
    {
        var viewModel = await ConnectAsync(_ => { });
        var add = OpenAdd(viewModel);

        add.Address = address;

        Assert.False(add.AddCommand.CanExecute(null));
    }

    [Fact]
    public async Task Weghalen_OnTheCardOfAWled_RemovesItByItsId()
    {
        var viewModel = await ConnectAsync(api => api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120));
        var add = OpenAdd(viewModel);
        add.Address = "192.168.1.50";
        await add.AddCommand.ExecuteAsync(null);

        viewModel.Wled.RemoveCommand.Execute("wled:192.168.1.50");

        Assert.Contains("wled remove wled:192.168.1.50", Api.Calls);
        Assert.Equal(["strip", "fan"], viewModel.Lamps.Lamps.Select(lamp => lamp.DeviceId));
    }

    [Fact]
    public async Task Weghalen_OnAGreyCard_RemovesItByItsAddress()
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Kast]);

        viewModel.Wled.RemoveCommand.Execute("wled-kast.local");

        Assert.Contains("wled remove wled-kast.local", Api.Calls);
        Assert.Empty(viewModel.Wled.Unreachable);
        Assert.False(viewModel.Wled.HasUnreachable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Weghalen_WithoutAnIdOrAddress_SendsNothing(string? idOrHost)
    {
        var viewModel = await ConnectAsync(api => api.WledDevices = [Kast]);

        viewModel.Wled.RemoveCommand.Execute(idOrHost);

        Assert.DoesNotContain(Api.Calls, call => call.StartsWith("wled remove", StringComparison.Ordinal));
    }

    // The real devices of OpenRGB first, then the WLEDs, then the simulated ones.
    [Fact]
    public async Task Connect_WithAWled_ShowsItAfterOpenRgbAndBeforeTheSimulatedDevices()
    {
        var viewModel = await ConnectAsync(api => api.Devices =
        [
            TestDevices.Create("sim-wled", "Gesimuleerde WLED", DeviceType.LedStrip, 30, DeviceSource.Simulated) with { IsWled = true },
            TestDevices.Create("wled:192.168.1.50", "WLED-Bureau", DeviceType.LedStrip, 120) with { IsWled = true },
            TestDevices.Create("fan", "Fan", DeviceType.Fan, 2),
        ]);

        Assert.Equal(["fan", "wled:192.168.1.50", "sim-wled"], viewModel.Lamps.Lamps.Select(lamp => lamp.DeviceId));
        Assert.Equal(["Echte apparaten (OpenRGB)", "WLED", "Gesimuleerde apparaten"], viewModel.Lamps.Lamps.Select(lamp => lamp.Device.Group));
        Assert.Equal([false, true, false], viewModel.Lamps.Lamps.Select(lamp => lamp.Device.CanRemove));
        Assert.Equal("WLED-Bureau weghalen", viewModel.Lamps.Lamps[1].RemoveAccessibleName);
    }

    private WledAddViewModel OpenAdd(MainViewModel viewModel)
    {
        viewModel.Wled.AddCommand.Execute(null);
        return _dialogs.AddWledShown[^1];
    }

    private Task<MainViewModel> ConnectAsync(Action<FakeEngineApi> arrange) =>
        ConnectedViewModel.CreateAsync(arrange, _connector, dialogs: _dialogs);
}
