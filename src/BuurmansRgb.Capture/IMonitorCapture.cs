using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;

namespace BuurmansRgb.Capture;

internal interface IMonitorCapture : IDisposable
{
    CaptureFailure LastFailure { get; }

    TimeSpan LastShrinkTime { get; }

    DuplicationMethod LastMethod { get; }

    // Opens what is not open yet, so after a failure the next call tries again.
    CaptureStatus Capture(TimeSpan timeout, ScreenFrame frame);

    // The next call looks the monitor up again by its device path.
    void Close();
}
