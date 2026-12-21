using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Tests;

public sealed class DeviceItemTests
{
    // The Dutch name of every device type, or null while it has none in Strings.resx. A new type, a
    // renamed type or a mistyped "DeviceType_<type>" key makes TypeName_OfEveryDeviceType fail.
    private static readonly Dictionary<DeviceType, string?> DutchTypeNames = new()
    {
        [DeviceType.Motherboard] = "Moederbord",
        [DeviceType.Ram] = "RAM",
        [DeviceType.Gpu] = "Videokaart",
        [DeviceType.Fan] = "Ventilator",
        [DeviceType.LedStrip] = "LED-strip",
        [DeviceType.Case] = "Behuizing",
        [DeviceType.Keyboard] = "Toetsenbord",
        [DeviceType.Mouse] = "Muis",
        [DeviceType.Headset] = "Headset",
        [DeviceType.Mousemat] = "Muismat",
        [DeviceType.HeadsetStand] = "Headsetstandaard",
        [DeviceType.Speaker] = "Speaker",
        [DeviceType.Gamepad] = "Gamepad",
        [DeviceType.Microphone] = "Microfoon",
        [DeviceType.Keypad] = "Keypad",
        [DeviceType.Other] = null,
    };

    [Fact]
    public void ToString_IsTheNameForAScreenReader()
    {
        Assert.Equal("Fan", DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12)).ToString());
    }

    [Fact]
    public void ToString_OfATwin_TakesTheLocationLabelAlong()
    {
        var stick = DeviceItem.For(TestDevices.Create("ram-2", "ENE DRAM 2", DeviceType.Ram, 8), "Adres 0x71");

        Assert.Equal("ENE DRAM 2 · Adres 0x71", stick.ToString());
        Assert.Equal(stick.ToString(), stick.DisplayName);
    }

    [Fact]
    public void TypeName_OfEveryDeviceType()
    {
        Assert.Equal(Enum.GetValues<DeviceType>(), DutchTypeNames.Keys.Order());
        Assert.All(DutchTypeNames, pair =>
            Assert.Equal(pair.Value, DeviceItem.For(TestDevices.Create("id", "Device", pair.Key, 1)).TypeName));
    }

    [Fact]
    public void For_MotherboardWithZones_ShowsTypeLedsAndZones()
    {
        var motherboard = new DeviceInfo("board", "ASUS TUF GAMING B650-PLUS", DeviceType.Motherboard, 7,
            [RgbZone.Fixed("Mainboard", 6), RgbZone.Fixed("RGB header", 1), new RgbZone("ARGB header", 0, 0, 120)]) { Source = DeviceSource.Hardware };

        var item = DeviceItem.For(motherboard);

        Assert.Equal("board", item.DeviceId);
        Assert.Equal("ASUS TUF GAMING B650-PLUS", item.Name);
        Assert.Equal(DeviceType.Motherboard, item.Type);
        Assert.Equal("Moederbord", item.TypeName);
        Assert.Equal("Moederbord · 7 LED's in 3 zones", item.Details);
    }

    [Fact]
    public void For_RamStickWithOneZone_ShowsTypeAndLeds()
    {
        var item = DeviceItem.For(TestDevices.Create("ram", "ENE DRAM", DeviceType.Ram, 8));

        Assert.Equal("RAM", item.TypeName);
        Assert.Equal("RAM · 8 LED's", item.Details);
    }

    [Fact]
    public void For_GpuWithLightBarAndLogo_ShowsTypeLedsAndZones()
    {
        var gpu = new DeviceInfo("gpu", "ASUS ROG STRIX RTX 4080", DeviceType.Gpu, 13,
            [RgbZone.Fixed("Light bar", 12), RgbZone.Fixed("Logo", 1)]) { Source = DeviceSource.Hardware };

        var item = DeviceItem.For(gpu);

        Assert.Equal(DeviceType.Gpu, item.Type);
        Assert.Equal("Videokaart", item.TypeName);
        Assert.Equal("Videokaart · 13 LED's in 2 zones", item.Details);
    }

    [Fact]
    public void For_FanWithOneRing_ShowsTypeAndLeds()
    {
        var item = DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12));

        Assert.Equal("Ventilator", item.TypeName);
        Assert.Equal("Ventilator · 12 LED's", item.Details);
    }

    [Fact]
    public void For_KeyboardWithOneZone_ShowsTypeAndLeds()
    {
        var item = DeviceItem.For(TestDevices.Create("keyboard", "Keyboard", DeviceType.Keyboard, 104));

        Assert.Equal("Toetsenbord", item.TypeName);
        Assert.Equal("Toetsenbord · 104 LED's", item.Details);
    }

    [Fact]
    public void For_MouseWithZones_ShowsTypeLedsAndZones()
    {
        var mouse = new DeviceInfo("mouse", "Logitech G502 HERO", DeviceType.Mouse, 2,
            [RgbZone.Fixed("Logo", 1), RgbZone.Fixed("DPI", 1)]) { Source = DeviceSource.Hardware };

        var item = DeviceItem.For(mouse);

        Assert.Equal(DeviceType.Mouse, item.Type);
        Assert.Equal("Muis", item.TypeName);
        Assert.Equal("Muis · 2 LED's in 2 zones", item.Details);
    }

    [Fact]
    public void For_TypeWithoutDutchName_ShowsOnlyTheLeds()
    {
        var item = DeviceItem.For(TestDevices.Create("mousemat", "Mousemat", DeviceType.Other, 15));

        Assert.Null(item.TypeName);
        Assert.Equal("15 LED's", item.Details);
    }

    [Theory]
    [InlineData(DeviceSource.Hardware, "Echte apparaten (OpenRGB)")]
    [InlineData(DeviceSource.Simulated, "Gesimuleerde apparaten")]
    public void For_RealOrSimulated_HasItsHeading(DeviceSource source, string group)
    {
        var device = TestDevices.Create("fan", "Fan", DeviceType.Fan, 12, source);

        Assert.Equal(group, DeviceItem.For(device).Group);
    }

    // The simulated WLED stays with the other simulated devices, and goes with their switch.
    [Theory]
    [InlineData(DeviceSource.Hardware, "WLED", true)]
    [InlineData(DeviceSource.Simulated, "Gesimuleerde apparaten", false)]
    public void For_WhenTheDeviceIsAWled_HasItsHeadingAndWhetherItCanBeRemoved(DeviceSource source, string group, bool canRemove)
    {
        var device = TestDevices.Create("wled", "WLED-Bureau", DeviceType.LedStrip, 120, source) with { IsWled = true };

        var item = DeviceItem.For(device);

        Assert.True(item.IsWled);
        Assert.Equal(group, item.Group);
        Assert.Equal(canRemove, item.CanRemove);
    }

    [Fact]
    public void For_WhenTheDeviceIsNoWled_CannotBeRemoved()
    {
        var item = DeviceItem.For(TestDevices.Create("strip", "LED strip", DeviceType.LedStrip, 60));

        Assert.False(item.IsWled);
        Assert.False(item.CanRemove);
    }

    // A new source without "DeviceSource_<source>" in Strings.resx would end up with "all devices".
    [Fact]
    public void For_EverySource_HasAHeading() =>
        Assert.All(Enum.GetValues<DeviceSource>(), source =>
            Assert.NotNull(DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12, source)).Group));

    [Fact]
    public void For_WithALocationLabel_ShowsItAndTheWholeLocationAsToolTip()
    {
        var stick = TestDevices.Create("ram", "ENE DRAM 2", DeviceType.Ram, 8) with { Location = new DeviceLocation("PIIX4", "0x52") };

        var item = DeviceItem.For(stick, "Adres 0x52");

        Assert.Equal("Adres 0x52", item.LocationLabel);
        Assert.True(item.ShowsLocationLabel);
        Assert.Equal("Locatie: PIIX4, adres 0x52", item.LocationToolTip);
    }

    // A device without a twin needs no label; its location stays in the tooltip.
    [Fact]
    public void For_WithoutALocationLabel_HasTheLocationOnlyAsToolTip()
    {
        var keyboard = TestDevices.Create("keyboard", "Keyboard", DeviceType.Keyboard, 104) with { Location = new DeviceLocation(@"HID: \\?\hid#vid_1b1c") };

        var item = DeviceItem.For(keyboard);

        Assert.False(item.ShowsLocationLabel);
        Assert.Equal(@"Locatie: HID: \\?\hid#vid_1b1c", item.LocationToolTip);
    }

    [Fact]
    public void For_DeviceWithoutLocation_ShowsNone()
    {
        var item = DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12));

        Assert.Null(item.LocationLabel);
        Assert.False(item.ShowsLocationLabel);
        Assert.Null(item.LocationToolTip);
    }

    // A long name is cut off on a narrow card; the tooltip holds the whole one.
    [Fact]
    public void CardToolTip_DeviceWithoutLocation_IsTheWholeName()
    {
        var item = DeviceItem.For(TestDevices.Create("fan", "Gesimuleerde ventilator met twee ringen", DeviceType.Fan, 12));

        Assert.Equal("Gesimuleerde ventilator met twee ringen", item.CardToolTip);
    }

    [Fact]
    public void CardToolTip_DeviceWithALocation_IsTheNameAndTheWholeLocation()
    {
        var stick = TestDevices.Create("ram", "ENE DRAM 2", DeviceType.Ram, 8) with { Location = new DeviceLocation("PIIX4", "0x52") };

        var item = DeviceItem.For(stick, "Adres 0x52");

        Assert.Equal($"ENE DRAM 2{Environment.NewLine}Locatie: PIIX4, adres 0x52", item.CardToolTip);
    }

    [Theory]
    [InlineData(DeviceSource.Hardware, false)]
    [InlineData(DeviceSource.Simulated, true)]
    public void For_IsSimulatedOnlyForASimulatedDevice(DeviceSource source, bool isSimulated)
    {
        Assert.Equal(isSimulated, DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12, source)).IsSimulated);
    }

    [Fact]
    public void For_DeviceWithDirectMode_WarnsNothing()
    {
        var item = DeviceItem.For(TestDevices.Create("fan", "Fan", DeviceType.Fan, 12), "Adres 0x52");

        Assert.False(item.LacksDirectMode);
        Assert.Equal("Adres 0x52", item.AccessibleHelpText);
    }

    [Fact]
    public void For_DeviceWithoutDirectMode_WarnsAndSaysSoToScreenReaders()
    {
        var gpu = TestDevices.Create("gpu", "Old GPU", DeviceType.Gpu, 4) with { HasDirectMode = false };

        var item = DeviceItem.For(gpu);

        Assert.True(item.LacksDirectMode);
        Assert.Equal("Volgt de kleur misschien niet", item.AccessibleHelpText);
    }

    [Fact]
    public void For_TwinWithoutDirectMode_GivesScreenReadersBothTexts()
    {
        var gpu = TestDevices.Create("gpu", "Old GPU 2", DeviceType.Gpu, 4) with { HasDirectMode = false };

        var item = DeviceItem.For(gpu, "Op NVIDIA GPU 1");

        Assert.Equal("Op NVIDIA GPU 1. Volgt de kleur misschien niet", item.AccessibleHelpText);
    }

    [Fact]
    public void AllDevices_HasNoIdNoTypeAndNoHeading()
    {
        var item = DeviceItem.AllDevices(3);

        Assert.Null(item.DeviceId);
        Assert.Null(item.Type);
        Assert.Null(item.Group);
        Assert.Equal("3 apparaten", item.Details);
    }

    [Theory]
    [InlineData(0, "0 apparaten")]
    [InlineData(1, "1 apparaat")]
    [InlineData(2, "2 apparaten")]
    public void AllDevices_CountsDevicesInSingularAndPlural(int deviceCount, string expected)
    {
        Assert.Equal(expected, DeviceItem.AllDevices(deviceCount).Details);
    }
}
