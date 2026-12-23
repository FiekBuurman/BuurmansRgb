using System.Runtime.InteropServices;
using System.Windows.Interop;
using BuurmansRgb.Screen.Monitors;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Views;

// A bare window instead of a Window: WPF places a Window with the scale of the main monitor. This one
// is born on its own monitor in physical pixels, so Windows has nothing to scale or move. It never
// gets the focus and has no button in the taskbar.
internal sealed partial class MonitorNumberWindow : IDisposable
{
    private const int Popup = unchecked((int)0x80000000);
    private const int Topmost = 0x00000008;
    private const int ClickThrough = 0x00000020;
    private const int ToolWindow = 0x00000080;
    private const int NoActivate = 0x08000000;
    private const int ShowWithoutActivating = 4;

    private readonly HwndSource _source;

    public MonitorNumberWindow(MonitorNumberPlace place)
    {
        using var physicalPixels = new PhysicalPixelScope();
        var parameters = new HwndSourceParameters(nameof(MonitorNumberWindow))
        {
            WindowStyle = Popup,
            ExtendedWindowStyle = Topmost | ClickThrough | ToolWindow | NoActivate,
        };
        parameters.SetPosition(place.Area.X, place.Area.Y);
        parameters.SetSize(place.Area.Width, place.Area.Height);
        _source = new HwndSource(parameters) { RootVisual = new MonitorNumberView(place.Text) };
    }

    internal nint Handle => _source.Handle;

    public void Show()
    {
        using var physicalPixels = new PhysicalPixelScope();
        ShowWindow(_source.Handle, ShowWithoutActivating);
    }

    public void Dispose() => _source.Dispose();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);
}
