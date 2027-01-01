using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;
using BuurmansRgb.UI.Views;
using BuurmansRgb.UI.Views.Pages;

namespace BuurmansRgb.UI.Tests;

// The place of the LEDs around the monitor on Kleur, with the keyboard and for a screen reader, in a
// window off screen.
[Collection(AppThemeCollection.Name)]
public sealed class ScreenLayoutEditorViewTests
{
    private const string WledId = "wled";

    private static readonly DeviceInfo Wled = TestDevices.Create(WledId, "WLED-Bureau", DeviceType.LedStrip, 100) with { IsWled = true };
    private static readonly ScreenLayout Layout = new() { MonitorId = "right", MonitorName = "LG", Leds = new(30, 20, 30, 20) };

    private readonly FakeEngineConnector _connector = new();

    private FakeEngineApi Api => _connector.Connection.FakeApi;

    [Theory]
    [InlineData("Rechtsboven")]
    [InlineData("Tegen de klok in")]
    [InlineData("Rustig")]
    public async Task Choice_WhenClicked_StaysTheOnlyOneOfItsGroupAndIsSentOnce(string name)
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var radio = PageViews.Named<RadioButton>(editor, name);

            Select(radio);

            Assert.True(radio.IsChecked);
            var group = Assert.IsType<WrapPanel>(radio.Parent).Children.OfType<RadioButton>();
            Assert.Equal(radio, Assert.Single(group, choice => choice.IsChecked == true));
        });

        Assert.Single(Api.Calls, $"screen {WledId}");
        var expected = name switch
        {
            "Rechtsboven" => Layout with { StartCorner = ScreenCorner.TopRight },
            "Rustig" => Layout with { Smoothing = ScreenLayoutEditorViewModel.CalmSmoothing },
            _ => Layout with { IsClockwise = false },
        };
        Assert.Equal(expected, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task Stepper_WhenIncreased_SendsAndReadsOutTheCountAndWhatIsLeft()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var assignment = (TextBlock)editor.FindName("AssignmentText");
            using var live = LiveRegionCapture.Start();

            ((IInvokeProvider)new RepeatButtonAutomationPeer(PageViews.Named<RepeatButton>(editor, "Boven: één LED meer")).GetPattern(PatternInterface.Invoke)).Invoke();
            OffscreenWindow.WaitUntilIdle();

            Assert.Equal("1 LED te veel ingedeeld. De strip heeft er 100.", assignment.Text);
            Assert.Contains(assignment, live.Announced);
            Assert.Contains(live.Announced, element => AutomationProperties.GetName(element) == "Boven: 31 LED's");
        });

        Assert.Equal(Layout with { Leds = new(31, 20, 30, 20) }, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task Drawing_WhenAFrameComes_HasThePlacesAndTheColorsOfTheChosenWled()
    {
        using var viewModel = await ConnectAsync();
        Api.Devices = [TestDevices.Create("fan", "Fan", DeviceType.Fan, 2), Wled];
        Api.RaiseDevicesChanged();
        RgbColor[] colors = [Blue, .. Enumerable.Repeat(Green, Wled.LedCount - 1)];

        AppTheme.Run(panel =>
        {
            var drawing = (ScreenLayoutView)Show(panel, viewModel).FindName("LayoutDrawing");

            Api.RaiseFrame(new LightingFrame(1, [DeviceFrame.FromColors("fan", [Red, Red]), DeviceFrame.FromColors(WledId, colors)]));
            OffscreenWindow.WaitUntilIdle();

            Assert.Equal(colors, drawing.Colors);
            Assert.Equal(Layout.PlaceLeds(Wled.LedCount), drawing.Places);
        });
    }

    [Fact]
    public async Task EveryControl_IsReachedWithTab()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var stops = AppTheme.Descendants<ButtonBase>(editor)
                .Where(button => button.TemplatedParent is not Slider)
                .Cast<UIElement>()
                .Concat(AppTheme.Descendants<Slider>(editor))
                .ToList();

            Assert.Equal(1 + 9 + 10 + 2, stops.Count);
            Assert.All(stops, stop => Assert.True(PageViews.ReachedWithTab(editor, stop), $"'{AutomationProperties.GetName(stop)}' is not reached."));
        });
    }

    [Fact]
    public async Task Editor_HasNamedGroupsAndControls()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<ColorPage>(panel, viewModel);
            var tree = PageViews.AutomationTree(page);

            var groups = tree.Where(peer => peer.GetClassName() == nameof(ChoiceGroup)).Select(peer => peer.GetName()).ToList();
            Assert.Contains("Waar zit LED 1?", groups);
            Assert.Contains("Welke kant loopt de strip op?", groups);
            Assert.Contains("Vloeiing", groups);
            Assert.Contains(tree, peer => peer.GetAutomationControlType() == AutomationControlType.Slider && peer.GetName() == "Diepte");
            Assert.Contains(tree, peer => peer.GetAutomationControlType() == AutomationControlType.Slider && peer.GetName() == "Kleurkracht");
            Assert.Equal(["Boven", "Rechts", "Onder", "Links", "Gat onderaan"], tree.OfType<ItemAutomationPeer>().Where(item => item.Item is LedCountStepperViewModel).Select(item => item.GetName()));
        });
    }

    [Fact]
    public async Task DepthSlider_WhenAnArrowIsPressed_ChangesOnePercent()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var slider = PageViews.Named<Slider>(editor, "Diepte");
            Assert.True(slider.Focus());

            PageViews.Press(slider, Key.Right);
        });

        Assert.Equal(Layout with { Depth = Layout.Depth + 1 }, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task ColorStrengthSlider_WhenAnArrowIsPressed_ChangesOnePercent()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var slider = PageViews.Named<Slider>(editor, "Kleurkracht");
            Assert.True(slider.Focus());

            PageViews.Press(slider, Key.Right);
        });

        Assert.Equal(Layout with { ColorStrength = Layout.ColorStrength + 1 }, Api.ScreenLayouts[WledId]);
    }

    [Fact]
    public async Task FirstLedButton_WhenClicked_ShowsTheFirstLedOfTheWled()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var editor = Show(panel, viewModel);
            var button = AppTheme.Descendants<Button>(editor).Single(button => Equals(button.Content, "LED 1 laten oplichten"));

            PageViews.Click(button);

            Assert.True(button.IsEnabled);
        });

        Assert.Contains($"first-led {WledId}", Api.Calls);
        Assert.Empty(Api.ScreenLayouts);
    }

    [Fact]
    public async Task MissingMonitor_WhenTheMonitorGoes_IsReadOut()
    {
        using var viewModel = await ConnectAsync();

        AppTheme.Run(panel =>
        {
            var page = PageViews.Show<ColorPage>(panel, viewModel);
            using var live = LiveRegionCapture.Start();

            Api.ScreenMonitors = [new ScreenMonitor("left", "Dell", IsMain: true)];
            Api.RaiseScreenMonitorsChanged();
            OffscreenWindow.WaitUntilIdle();

            Assert.Contains(live.Announced, element => element is TextBlock { IsVisible: true } text && text.Text == viewModel.Screen.MissingMonitorText);
        });
    }

    private static ScreenLayoutEditor Show(StackPanel panel, MainViewModel viewModel)
    {
        var editor = (ScreenLayoutEditor)PageViews.Show<ColorPage>(panel, viewModel).FindName("ScreenLayoutEditor");
        Assert.True(editor.IsVisible);
        return editor;
    }

    private static void Select(RadioButton radio)
    {
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(radio).GetPattern(PatternInterface.SelectionItem)).Select();
        OffscreenWindow.WaitUntilIdle();
    }

    private async Task<MainViewModel> ConnectAsync()
    {
        var viewModel = await ConnectedViewModel.CreateAsync(
            api =>
            {
                api.Devices = [Wled];
                api.Effects = [EffectIds.Static, EffectIds.Screen];
                api.ScreenMonitors = [new ScreenMonitor("left", "Dell", IsMain: true), new ScreenMonitor("right", "LG", IsMain: false)];
                api.Lighting[WledId] = new LightingInfo(Red, 1, EffectIds.Screen, Screen: Layout);
            },
            _connector);
        viewModel.SelectedDevice = viewModel.Devices.Single(device => device.DeviceId == WledId);
        return viewModel;
    }
}
