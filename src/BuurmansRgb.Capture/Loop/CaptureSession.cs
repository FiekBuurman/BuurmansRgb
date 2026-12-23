using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;

namespace BuurmansRgb.Capture.Loop;

// What the capture of one monitor does in one round, without the waiting in between.
internal sealed class CaptureSession(IMonitorCapture capture, Action<ScreenFrame> publish)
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
            publish(_frame);
        }

        return new CaptureRound(status, TimeSpan.Zero);
    }

    private TimeSpan Recover()
    {
        var plan = RecoveryPolicy.GetPlan(capture.LastFailure, _failedAttempts);
        _failedAttempts++;
        if (plan.ShouldReplaceDevice)
        {
            capture.Close();
        }
        else
        {
            capture.CloseDuplication();
        }

        return plan.Delay;
    }
}
