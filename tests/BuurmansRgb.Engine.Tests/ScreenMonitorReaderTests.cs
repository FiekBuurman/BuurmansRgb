using BuurmansRgb.Core;
using BuurmansRgb.Engine.ScreenCapture;
using BuurmansRgb.Screen.Monitors;

namespace BuurmansRgb.Engine.Tests;

public sealed class ScreenMonitorReaderTests
{
    [Fact]
    public void ToMonitors_WhenTwoHaveTheSameName_NumbersThemAndPutsTheMainOneFirst()
    {
        // Arrange
        var first = new DisplayTarget("path-1", "DELL U2720Q", @"\\.\DISPLAY1", IsMain: false, IsBuiltIn: false);
        var second = new DisplayTarget("path-2", "DELL U2720Q", @"\\.\DISPLAY2", IsMain: true, IsBuiltIn: false);

        // Act
        var monitors = ScreenMonitorReader.ToMonitors([second, first]);

        // Assert
        Assert.Equal(
            [new ScreenMonitor("path-2", "DELL U2720Q (2)", IsMain: true), new ScreenMonitor("path-1", "DELL U2720Q", IsMain: false)],
            monitors);
    }

    [Fact]
    public void ToMonitors_WhenAMonitorHasNoName_GivesAReadableOne()
    {
        // Arrange
        var laptop = new DisplayTarget("path-1", Name: null, @"\\.\DISPLAY1", IsMain: true, IsBuiltIn: true);
        var other = new DisplayTarget("path-2", Name: null, @"\\.\DISPLAY2", IsMain: false, IsBuiltIn: false);

        // Act
        var monitors = ScreenMonitorReader.ToMonitors([laptop, other]);

        // Assert
        Assert.Equal(["Ingebouwd scherm", "Monitor"], monitors.Select(monitor => monitor.Name));
    }

    [Fact]
    public void ToMonitors_WhenTheMainMonitorIsCloned_HasOneMainMonitor()
    {
        // Arrange
        var laptop = new DisplayTarget("path-1", "Laptop", @"\\.\DISPLAY1", IsMain: true, IsBuiltIn: true);
        var beamer = new DisplayTarget("path-2", "Beamer", @"\\.\DISPLAY1", IsMain: true, IsBuiltIn: false);

        // Act
        var monitors = ScreenMonitorReader.ToMonitors([laptop, beamer]);

        // Assert
        Assert.Single(monitors, monitor => monitor.IsMain);
    }
}
