using BuurmansRgb.Screen.Monitors;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

public sealed class MonitorNumberPlaceTests
{
    private static readonly DisplayTarget Main = new("main", "Dell", @"\\.\DISPLAY1", IsMain: true, IsBuiltIn: false);
    private static readonly DisplayTarget Left = new("left", "LG", @"\\.\DISPLAY2", IsMain: false, IsBuiltIn: false);

    private readonly Dictionary<string, DisplayArea> _areas = new()
    {
        [Main.GdiDeviceName] = new(0, 0, 3840, 2160),
        [Left.GdiDeviceName] = new(-1920, 300, 1920, 1080),
    };

    [Fact]
    public void Of_TwoMonitors_PutsEachNumberAtTheBottomLeftOfItsOwnMonitor()
    {
        var places = Of(["main", "left"], [Left, Main]);

        Assert.Equal(
            [
                new MonitorNumberPlace("1", new DisplayArea(108, 2160 - 108 - 540, 540, 540)),
                new MonitorNumberPlace("2", new DisplayArea(-1920 + 54, 300 + 1080 - 54 - 270, 270, 270)),
            ],
            places);
    }

    // Windows and the engine do not always write the path in the same case.
    [Fact]
    public void Of_PathInAnotherCase_FindsTheMonitor()
    {
        Assert.Equal("1", Assert.Single(Of(["LEFT"], [Main, Left])).Text);
    }

    [Fact]
    public void Of_MirroredMonitors_ShareOnePlace()
    {
        var mirrored = Left with { GdiDeviceName = Main.GdiDeviceName };

        var place = Assert.Single(Of(["main", "left"], [Main, mirrored]));

        Assert.Equal("1 | 2", place.Text);
        Assert.Equal(1080, place.Area.Width);
    }

    [Fact]
    public void Of_MonitorThatIsGone_KeepsTheNumberOfTheOthers()
    {
        Assert.Equal("2", Assert.Single(Of(["main", "left"], [Left])).Text);

        _areas.Remove(Left.GdiDeviceName);
        Assert.Equal("1", Assert.Single(Of(["main", "left"], [Main, Left])).Text);
    }

    // A narrow monitor on its side that shows three pictures.
    [Fact]
    public void Of_ManyNumbersOnANarrowMonitor_StaysOnTheMonitor()
    {
        _areas[Main.GdiDeviceName] = new(0, 0, 1080, 1920);
        var targets = new[] { Main, Left with { GdiDeviceName = Main.GdiDeviceName }, new DisplayTarget("third", null, Main.GdiDeviceName, IsMain: false, IsBuiltIn: false) };

        var area = Assert.Single(Of(["main", "left", "third"], targets)).Area;

        Assert.Equal(1080 - 96, area.X + area.Width);
    }

    private IReadOnlyList<MonitorNumberPlace> Of(IReadOnlyList<string> ids, IReadOnlyList<DisplayTarget> targets) =>
        MonitorNumberPlace.Of(ids, targets, _areas.GetValueOrDefault);
}
