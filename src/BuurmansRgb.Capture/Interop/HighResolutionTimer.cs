using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace BuurmansRgb.Capture.Interop;

internal sealed unsafe class HighResolutionTimer : IDisposable
{
    private const uint TimerAllAccess = 0x1F0003;
    private const uint WaitForever = 0xFFFFFFFF;

    private HANDLE _timer;

    public HighResolutionTimer()
    {
        _timer = PInvoke.CreateWaitableTimerEx(null, (PCWSTR)null, PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TimerAllAccess);
        if (_timer.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    public void WaitUntil(long timestamp)
    {
        var remaining = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), timestamp);
        if (remaining <= TimeSpan.Zero)
        {
            return;
        }

        // A negative due time is relative to now.
        var dueTime = -remaining.Ticks;
        if (!PInvoke.SetWaitableTimer(_timer, &dueTime, 0, null, null, false))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        PInvoke.WaitForSingleObject(_timer, WaitForever);
    }

    public void Dispose()
    {
        if (_timer.IsNull)
        {
            return;
        }

        PInvoke.CloseHandle(_timer);
        _timer = default;
    }
}
