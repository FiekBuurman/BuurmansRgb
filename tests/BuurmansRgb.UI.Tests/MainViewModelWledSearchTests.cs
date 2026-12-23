using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Services;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Tests;

public sealed class MainViewModelWledSearchTests
{
    private const string Unreachable = "Op dat adres antwoordt niets. Staat de WLED aan en zit hij op hetzelfde netwerk als deze pc?";
    private const string NameUnreachable = "Op die naam antwoordt niets. Kies bij Bewaren met voor IP-adres en voeg hem dan toe uit de lijst.";

    private static readonly FoundWled Bureau = new("wled-bureau.local", "192.168.1.50", "wled:aabbccddeeff");
    private static readonly FoundWled Kast = new("wled-kast.local", "192.168.1.51", "wled:aabbccddee00");

    private readonly FakeEngineConnector _connector = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeWledFinder _finder = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Fact]
    public async Task Add_WhenTheWindowOpens_DoesNotSearch()
    {
        var add = await OpenAddAsync();

        Assert.Equal(0, _finder.SearchCount);
        Assert.False(add.HasFound);
        Assert.True(add.SavesName);
        Assert.False(add.SavesIpAddress);
    }

    [Fact]
    public async Task Zoeken_WhenWledsAnswer_ListsThemByName()
    {
        _finder.Wleds.AddRange([Bureau, Kast]);
        var add = await OpenAddAsync();

        await add.SearchCommand.ExecuteAsync(null);

        Assert.Equal([new("wled-bureau", "wled-bureau.local"), new("wled-kast", "wled-kast.local")], add.Found);
        Assert.Equal("wled-bureau toevoegen", add.Found[0].AddAccessibleName);
        Assert.True(add.HasFound);
        Assert.Equal("2 WLED's gevonden.", add.Message);
        Assert.False(add.IsProblem);
        Assert.False(add.IsBusy);
    }

    [Fact]
    public async Task Zoeken_WhenOneWledAnswers_SaysOne()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync();

        await add.SearchCommand.ExecuteAsync(null);

        Assert.Equal("1 WLED gevonden.", add.Message);
    }

    [Theory]
    [InlineData("wled-bureau.local", null)]
    [InlineData("192.168.1.50", null)]
    [InlineData("192.168.1.99", "wled:aabbccddeeff")]
    public async Task Zoeken_WhenAWledIsAlreadyAdded_LeavesItOut(string host, string? id)
    {
        _finder.Wleds.AddRange([Bureau, Kast]);
        var add = await OpenAddAsync(api => api.WledDevices = [new(host, id, "Bureau", 120, true)]);

        await add.SearchCommand.ExecuteAsync(null);

        Assert.Equal("wled-kast", Assert.Single(add.Found).Name);
        Assert.Equal("1 WLED gevonden.", add.Message);
    }

    [Fact]
    public async Task Zoeken_WhenAllWledsAreAlreadyAdded_SaysThereIsNoneNew()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync(api => api.WledDevices = [new("192.168.1.50", null, "Bureau", 120, true)]);

        await add.SearchCommand.ExecuteAsync(null);

        Assert.False(add.HasFound);
        Assert.Equal("Geen nieuwe WLED's gevonden. Wat antwoordde, stond er al.", add.Message);
        Assert.False(add.IsProblem);
    }

    [Fact]
    public async Task Zoeken_WhenNothingAnswers_SaysSo()
    {
        var add = await OpenAddAsync();

        await add.SearchCommand.ExecuteAsync(null);

        Assert.False(add.HasFound);
        Assert.Equal("Geen WLED's gevonden. Staan ze aan en zitten ze op hetzelfde netwerk als deze pc? Het adres typen kan ook.", add.Message);
        Assert.False(add.IsProblem);
    }

    [Fact]
    public async Task Zoeken_WhenItFails_SaysSoAsAProblemAndCanSearchAgain()
    {
        _finder.Exception = new IOException("Test failure.");
        var add = await OpenAddAsync();

        await add.SearchCommand.ExecuteAsync(null);

        Assert.Equal("Zoeken lukte niet. Probeer het nog een keer, of typ het adres.", add.Message);
        Assert.True(add.IsProblem);
        _finder.Exception = null;
        _finder.Wleds.Add(Bureau);
        await add.SearchCommand.ExecuteAsync(null);
        Assert.True(add.HasFound);
        Assert.False(add.IsProblem);
    }

    [Fact]
    public async Task Zoeken_WhileItSearches_SaysSoAndSearchesOnce()
    {
        var gate = new TaskCompletionSource();
        _finder.Gate = gate.Task;
        var add = await OpenAddAsync();
        add.Address = "192.168.1.50";

        var searching = add.SearchCommand.ExecuteAsync(null);
        await add.SearchCommand.ExecuteAsync(null);

        Assert.Equal("Even rondkijken op je netwerk…", add.Message);
        Assert.True(add.IsBusy);
        Assert.True(add.SearchCommand.CanExecute(null));
        Assert.False(add.AddCommand.CanExecute(null));
        Assert.Equal(1, _finder.SearchCount);
        gate.SetResult();
        await searching;
        Assert.False(add.IsBusy);
    }

    [Fact]
    public async Task CancelSearch_WhileItSearches_StopsWithoutAMessage()
    {
        _finder.Gate = new TaskCompletionSource().Task;
        var add = await OpenAddAsync();
        var searching = add.SearchCommand.ExecuteAsync(null);

        add.CancelSearch();
        await searching.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(add.IsBusy);
        Assert.False(add.HasMessage);
        Assert.False(add.HasFound);
    }

    [Fact]
    public async Task SavesIpAddress_WhenChosen_ShowsAndAddsTheIpAddress()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync(api => api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "WLED-Bureau", 120));
        await add.SearchCommand.ExecuteAsync(null);

        add.SavesIpAddress = true;

        Assert.False(add.SavesName);
        var found = Assert.Single(add.Found);
        Assert.Equal(new FoundWledItem("wled-bureau", "192.168.1.50"), found);
        await add.AddFoundCommand.ExecuteAsync(found);
        Assert.Contains("wled add 192.168.1.50", Api.Calls);
    }

    [Fact]
    public async Task Zoeken_WhenAWledGivesOneKindOfAddress_UsesThatForBothChoices()
    {
        _finder.Wleds.AddRange([new("wled-bureau.local", null, null), new(null, "192.168.1.51", null)]);
        var add = await OpenAddAsync();

        await add.SearchCommand.ExecuteAsync(null);

        FoundWledItem[] expected = [new("wled-bureau", "wled-bureau.local"), new("192.168.1.51", "192.168.1.51")];
        Assert.Equal(expected, add.Found);
        add.SavesIpAddress = true;
        Assert.Equal(expected, add.Found);
    }

    [Fact]
    public async Task ToevoegenInTheList_WhenTheWledAnswers_AddsItAndKeepsTheOthersAndTheTypedAddress()
    {
        _finder.Wleds.AddRange([Bureau, Kast]);
        var add = await OpenAddAsync(api => api.WledProbes["wled-bureau.local"] = new(WledProbeOutcome.Found, "Bureau", 120));
        add.Address = "192.168.1.9";
        await add.SearchCommand.ExecuteAsync(null);

        await add.AddFoundCommand.ExecuteAsync(add.Found[0]);

        Assert.Contains("wled add wled-bureau.local", Api.Calls);
        Assert.Equal("Bureau, 120 LED's – erbij gezet.", add.Message);
        Assert.Equal("wled-kast", Assert.Single(add.Found).Name);
        Assert.Equal("192.168.1.9", add.Address);
    }

    [Fact]
    public async Task ToevoegenInTheList_WhenTheWledDoesNotAnswer_KeepsItInTheList()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync();
        await add.SearchCommand.ExecuteAsync(null);

        await add.AddFoundCommand.ExecuteAsync(add.Found[0]);

        Assert.Single(add.Found);
        Assert.True(add.IsProblem);
        Assert.True(add.AddFoundCommand.CanExecute(add.Found[0]));
    }

    [Fact]
    public async Task ToevoegenInTheList_WhenTheNameDoesNotAnswer_PointsToTheIpAddress()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync(api => api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "Bureau", 120));
        await add.SearchCommand.ExecuteAsync(null);

        await add.AddFoundCommand.ExecuteAsync(add.Found[0]);

        Assert.Equal(NameUnreachable, add.Message);
        Assert.True(add.IsProblem);
        add.SavesIpAddress = true;
        await add.AddFoundCommand.ExecuteAsync(Assert.Single(add.Found));
        Assert.Equal("Bureau, 120 LED's – erbij gezet.", add.Message);
        Assert.False(add.HasFound);
    }

    [Fact]
    public async Task Toevoegen_WhenTheTypedNameOfAFoundWledDoesNotAnswer_PointsToTheIpAddress()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync();
        await add.SearchCommand.ExecuteAsync(null);
        add.Address = "WLED-Bureau.local";

        await add.AddCommand.ExecuteAsync(null);

        Assert.Equal(NameUnreachable, add.Message);
    }

    [Theory]
    [InlineData("wled-bureau.local", null)]
    [InlineData(null, "192.168.1.50")]
    public async Task ToevoegenInTheList_WhenItsOnlyAddressDoesNotAnswer_AsksWhetherItIsOn(string? host, string? ipAddress)
    {
        _finder.Wleds.Add(new(host, ipAddress, null));
        var add = await OpenAddAsync();
        await add.SearchCommand.ExecuteAsync(null);

        await add.AddFoundCommand.ExecuteAsync(add.Found[0]);

        Assert.Equal(Unreachable, add.Message);
    }

    [Fact]
    public async Task ToevoegenInTheList_WhenTheIpAddressDoesNotAnswer_AsksWhetherItIsOn()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync();
        await add.SearchCommand.ExecuteAsync(null);
        add.SavesIpAddress = true;

        await add.AddFoundCommand.ExecuteAsync(add.Found[0]);

        Assert.Equal(Unreachable, add.Message);
    }

    [Fact]
    public async Task Toevoegen_WhenAFoundWledIsTypedByItsIpAddress_RemovesItFromTheList()
    {
        _finder.Wleds.Add(Bureau);
        var add = await OpenAddAsync(api => api.WledProbes["192.168.1.50"] = new(WledProbeOutcome.Found, "Bureau", 120));
        await add.SearchCommand.ExecuteAsync(null);
        add.Address = "192.168.1.50";

        await add.AddCommand.ExecuteAsync(null);

        Assert.False(add.HasFound);
        Assert.Equal(string.Empty, add.Address);
    }

    private async Task<WledAddViewModel> OpenAddAsync(Action<FakeEngineApi>? arrange = null)
    {
        var viewModel = await ConnectedViewModel.CreateAsync(arrange, _connector, dialogs: _dialogs, wledFinder: _finder);
        viewModel.Wled.AddCommand.Execute(null);
        return _dialogs.AddWledShown[^1];
    }
}
