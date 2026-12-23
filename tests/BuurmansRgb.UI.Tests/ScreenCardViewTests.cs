using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;
using BuurmansRgb.UI.Views.Pages;

namespace BuurmansRgb.UI.Tests;

// The monitor choice of Scherm in card 4 on Kleur, in a window off screen.
[Collection(AppThemeCollection.Name)]
public sealed class ScreenCardViewTests
{
    private static readonly DeviceInfo Wled = TestDevices.Create("wled", "WLED-Bureau", DeviceType.LedStrip, 120) with { IsWled = true };
    private static readonly ScreenLayout OnTheRight = new() { MonitorId = "right", MonitorName = "LG" };

    private readonly FakeEngineConnector _connector = new();
    private readonly FakeMonitorNumbers _numbers = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Fact]
    public async Task MonitorChoice_WhenTheWledShowsScherm_IsNamedAndSendsTheChoice()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<ColorPage>(panel, viewModel);
            var choice = (ComboBox)page.FindName("MonitorChoice");

            Assert.True(choice.IsVisible);
            Assert.Equal("Monitor", AutomationProperties.GetName(choice));
            Assert.Equal(viewModel.Screen.SelectedMonitor, choice.SelectedItem);

            choice.SelectedIndex = 1;
        });

        Assert.Equal("left", Api.ScreenLayouts["wled"].MonitorId);
    }

    [Fact]
    public async Task MonitorChoice_WhenTheMonitorsChange_KeepsTheChoice()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<ColorPage>(panel, viewModel);
            var choice = (ComboBox)page.FindName("MonitorChoice");

            viewModel.Screen.Clear();

            Assert.Equal(viewModel.Screen.SelectedMonitor, choice.SelectedItem);
            Assert.Equal("right", viewModel.Screen.SelectedMonitor?.Id);
        });

        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task MonitorNumbersButton_WhenClicked_ShowsTheNumbersAndIsReachedWithTab()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<ColorPage>(panel, viewModel);
            var card = (Panel)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent((ComboBox)page.FindName("MonitorChoice")));
            var button = AppTheme.Descendants<Button>(card).Single(button => Equals(button.Content, "Monitoren herkennen"));

            Assert.True(PageViews.ReachedWithTab(card, button));
            Assert.NotEmpty(AutomationProperties.GetHelpText(button));
            PageViews.Click(button);
        });

        Assert.Equal([["left", "right"]], _numbers.Shown);
    }

    private async Task<MainViewModel> ConnectAsync()
    {
        var viewModel = await ConnectedViewModel.CreateAsync(
            api =>
            {
                api.Devices = [Wled];
                api.Effects = [EffectIds.Static, EffectIds.Screen];
                api.ScreenMonitors = [new ScreenMonitor("left", "Dell", IsMain: true), new ScreenMonitor("right", "LG", IsMain: false)];
                api.Lighting["wled"] = new LightingInfo(Red, 1, EffectIds.Screen, Screen: OnTheRight);
            },
            _connector,
            monitorNumbers: _numbers);
        viewModel.SelectedDevice = viewModel.Devices.Single(device => device.DeviceId == "wled");
        return viewModel;
    }
}
