using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;

namespace BuurmansRgb.Capture.Loop;

// What the capture of one monitor does in one round, without the waiting in between.
internal sealed class CaptureSession(IMonitorCapture capture, MonitorLog log, Action<ScreenFrame> publish)
{
    private static readonly TimeSpan AcquireTimeout = TimeSpan.FromMilliseconds(250);

    private readonly ScreenFrame _frame = new();
    private int _failedAttempts;

    public CaptureRound CaptureNext()
    {
        var status = capture.Capture(AcquireTimeout, _frame);
        if (status == CaptureStatus.Failed)
        {
            return new CaptureRound(status, Recover());
        }

        // Only an image proves that the capture works again: a time-out also comes when the next call fails.
        if (status == CaptureStatus.NewFrame)
        {
            _failedAttempts = 0;
            log.OnImage(capture.LastMethod);
            publish(_frame);
        }

        return new CaptureRound(status, TimeSpan.Zero);
    }

    private TimeSpan Recover()
    {
        log.OnFailed(capture.LastFailure);
        var delay = RecoveryPolicy.GetDelay(capture.LastFailure, _failedAttempts);
        _failedAttempts++;

        // The device belongs to a Windows number and an adapter, and the monitor can have others by now.
        capture.Close();
        return delay;
    }
}
