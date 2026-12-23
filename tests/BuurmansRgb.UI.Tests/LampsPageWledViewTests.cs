using System.Windows.Automation;
using System.Windows.Controls;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Views.Pages;

namespace BuurmansRgb.UI.Tests;

// "WLED toevoegen", Weghalen and the grey cards on the real LampsPage, in a window off screen.
[Collection(AppThemeCollection.Name)]
public sealed class LampsPageWledViewTests
{
    private static readonly DeviceInfo Bureau = TestDevices.Create("wled:192.168.1.50", "WLED-Bureau", DeviceType.LedStrip, 120) with { IsWled = true };
    private static readonly DeviceInfo Strip = TestDevices.Create("strip", "LED strip", DeviceType.LedStrip, 3);
    private static readonly WledDeviceInfo Kast = new("wled-kast.local", null, "WLED-Kast", 0, false);

    private readonly FakeEngineConnector _connector = new();
    private readonly FakeDialogs _dialogs = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Fact]
    public async Task WledToevoegen_WhenClicked_OpensTheWindow()
    {
        using var viewModel = await ConnectedViewModel.CreateAsync(connector: _connector, dialogs: _dialogs);

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<LampsPage>(panel, viewModel);
            var link = PageViews.ById<Button>(page, "AddWled");
            Assert.True(link.IsVisible);
            Assert.Equal(Strings.WledAdd, link.Content);
            Assert.Equal(Strings.WledAddToolTip, AutomationProperties.GetHelpText(link));

            PageViews.Click(link);

            Assert.Single(_dialogs.AddWledShown);
        });
    }

    [Fact]
    public async Task WledToevoegen_WhenTheEngineDoesNotKnowWled_IsAway()
    {
        using var viewModel = await ConnectedViewModel.CreateAsync(api => api.KnowsWled = false, _connector, dialogs: _dialogs);

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<LampsPage>(panel, viewModel);

            Assert.False(PageViews.ById<Button>(page, "AddWled").IsVisible);
        });
    }

    // Only the card of a WLED has Weghalen, named after it for a screen reader.
    [Fact]
    public async Task Weghalen_OnTheCardOfAWled_RemovesItByItsId()
    {
        using var viewModel = await ConnectedViewModel.CreateAsync(api => api.Devices = [Strip, Bureau], _connector, dialogs: _dialogs);

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<LampsPage>(panel, viewModel);
            var remove = PageViews.Named<Button>(page, "WLED-Bureau weghalen");
            Assert.True(remove.IsVisible);
            Assert.Equal(Strings.WledRemove, remove.Content);
            Assert.False(PageViews.Named<Button>(page, "LED strip weghalen").IsVisible);
            Assert.Contains(AppTheme.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == Strings.WledGroup);

            PageViews.Click(remove);

            Assert.Contains("wled remove wled:192.168.1.50", Api.Calls);
        });
    }

    [Fact]
    public async Task GreyCard_WhenAWledDoesNotAnswer_ShowsItAndRemovesItByItsAddress()
    {
        using var viewModel = await ConnectedViewModel.CreateAsync(api => api.WledDevices = [Kast], _connector, dialogs: _dialogs);

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<LampsPage>(panel, viewModel);
            var texts = AppTheme.Descendants<TextBlock>(page).Where(text => text.IsVisible).Select(text => text.Text).ToList();
            Assert.Contains(Strings.WledUnreachableHeader, texts);
            Assert.Contains("WLED-Kast", texts);
            Assert.Contains("Niet bereikbaar · wled-kast.local", texts);
            var remove = PageViews.Named<Button>(page, "WLED-Kast weghalen");
            Assert.True(remove.IsVisible);

            PageViews.Click(remove);

            Assert.Contains("wled remove wled-kast.local", Api.Calls);
            Assert.DoesNotContain(AppTheme.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == Strings.WledUnreachableHeader);
        });
    }
}
