using Windows.Win32;
using Windows.Win32.UI.HiDpi;

namespace BuurmansRgb.Screen.Monitors;

// On this thread, until disposed, Windows takes and gives physical pixels, and a window made in it is
// not scaled. The settings app itself only knows the scale of the main monitor.
public sealed class PhysicalPixelScope : IDisposable
{
    private readonly DPI_AWARENESS_CONTEXT _previous =
        PInvoke.SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    public void Dispose() => PInvoke.SetThreadDpiAwarenessContext(_previous);
}
