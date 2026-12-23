using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using BuurmansRgb.Screen.Monitors;
using BuurmansRgb.UI.Services;
using BuurmansRgb.UI.Views;

namespace BuurmansRgb.UI.Tests;

// On the real monitors of this pc the window stays hidden: only its place and scale are read. It is
// shown off screen only.
[Collection(AppThemeCollection.Name)]
public sealed class MonitorNumberWindowTests
{
    private const uint NearestMonitor = 2;
    private const int EffectiveDpi = 0;
    private const int PerMonitorAware = 2;
    private const int ExtendedStyle = -20;
    private const int NoActivateToolWindowClickThroughTopmost = 0x08000000 | 0x80 | 0x20 | 0x8;

    [Fact]
    public void Window_OnEveryMonitorOfThisPc_IsOnThatMonitorAtItsScaleInPhysicalPixels() => AppTheme.Run(_ =>
    {
        var targets = DisplayTargetReader.GetTargets() ?? [];
        var places = MonitorNumberPlace.Of([.. targets.Select(target => target.DevicePath)], targets, DisplayAreaReader.Find);

        Assert.Equal(targets.Select(target => target.GdiDeviceName).Distinct().Count(), places.Count);
        foreach (var place in places)
        {
            using var window = new MonitorNumberWindow(place);
            using var physicalPixels = new PhysicalPixelScope();

            Assert.False(IsWindowVisible(window.Handle));
            Assert.Equal(place.Area, AreaOf(window.Handle));
            var monitor = MonitorFromWindow(window.Handle, NearestMonitor);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            Assert.True(GetMonitorInfo(monitor, ref info));
            var number = int.Parse(place.Text.Split(" | ")[0], System.Globalization.CultureInfo.InvariantCulture);
            var area = DisplayAreaReader.Find(targets[number - 1].GdiDeviceName);
            Assert.Equal(area, new DisplayArea(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top));
            Assert.Equal(0, GetDpiForMonitor(monitor, EffectiveDpi, out var dpi, out var _));
            Assert.Equal(dpi, GetDpiForWindow(window.Handle));
            // Windows never scales it, also on a pc whose monitors all have the same scale.
            Assert.Equal(PerMonitorAware, GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(window.Handle)));
        }
    });

    [Fact]
    public void Show_OffScreen_FillsTheWindowAndLeavesTheFocusWhereItWas() => AppTheme.Run(_ =>
    {
        var area = new DisplayArea((int)OffscreenWindow.Offset, (int)OffscreenWindow.Offset, 540, 540);
        var active = GetActiveWindow();
        using var window = new MonitorNumberWindow(new MonitorNumberPlace("2", area));

        window.Show();
        OffscreenWindow.WaitUntilIdle();

        Assert.True(IsWindowVisible(window.Handle));
        Assert.NotEqual(window.Handle, GetForegroundWindow());
        Assert.Equal(active, GetActiveWindow());
        Assert.Equal(NoActivateToolWindowClickThroughTopmost, GetWindowLong(window.Handle, ExtendedStyle) & NoActivateToolWindowClickThroughTopmost);
        using var physicalPixels = new PhysicalPixelScope();
        Assert.Equal(area, AreaOf(window.Handle));
        var source = Assert.IsType<HwndSource>(HwndSource.FromHwnd(window.Handle));
        var view = Assert.IsType<MonitorNumberView>(source.RootVisual);
        var scale = source.CompositionTarget.TransformToDevice.M11;
        Assert.Equal(area.Width, view.ActualWidth * scale, 1.0);
        Assert.Equal("2", ((TextBlock)view.FindName("Number")).Text);
    });

    [Fact]
    public void Dispose_WhenShown_TakesTheWindowAway() => AppTheme.Run(_ =>
    {
        var area = new DisplayArea((int)OffscreenWindow.Offset, (int)OffscreenWindow.Offset, 100, 100);
        var window = new MonitorNumberWindow(new MonitorNumberPlace("1", area));
        window.Show();
        var handle = window.Handle;

        window.Dispose();

        Assert.False(IsWindow(handle));
    });

    private static DisplayArea AreaOf(nint window)
    {
        Assert.True(GetWindowRect(window, out var rect));
        return new DisplayArea(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern nint GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindowDpiAwarenessContext(nint window);

    [DllImport("user32.dll")]
    private static extern int GetAwarenessFromDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;
    }
}
