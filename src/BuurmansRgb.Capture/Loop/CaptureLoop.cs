using System.Diagnostics;
using BuurmansRgb.Capture.Interop;
using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Core;

namespace BuurmansRgb.Capture.Loop;

internal sealed class CaptureLoop : IDisposable
{
    public static readonly TimeSpan DefaultStopTimeout = TimeSpan.FromSeconds(5);

    private readonly IMonitorCapture _capture;
    private readonly CaptureSession _session;
    private readonly Action<Exception> _onFailed;
    private readonly TimeSpan _stopTimeout;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stopSignal = new();
    private volatile int _framesPerSecond;

    // publish and onFailed are called on the capture thread.
    public CaptureLoop(
        IMonitorCapture capture,
        MonitorLog log,
        int framesPerSecond,
        Action<ScreenFrame> publish,
        Action<Exception> onFailed,
        TimeSpan? stopTimeout = null)
    {
        _capture = capture;
        _session = new CaptureSession(capture, log, publish);
        _onFailed = onFailed;
        _stopTimeout = stopTimeout ?? DefaultStopTimeout;
        _framesPerSecond = framesPerSecond;
        _thread = new Thread(Run) { IsBackground = true, Name = "Screen capture" };
    }

    public int FramesPerSecond
    {
        set => _framesPerSecond = value;
    }

    public void Start()
    {
        _thread.Start();
    }

    public void Dispose()
    {
        _stopSignal.Set();

        // A driver that hangs must not keep the rest waiting; the thread then still uses the signal.
        if (_thread.IsAlive && !_thread.Join(_stopTimeout))
        {
            return;
        }

        _stopSignal.Dispose();
    }

    internal static long GetNextRound(long plannedRound, long now, long interval, CaptureStatus status, TimeSpan shrinkTime)
    {
        var nextRound = plannedRound + interval;
        if (nextRound > now)
        {
            return nextRound;
        }

        // Nothing came during the whole round, so ask again at once: the first change after it should not have to wait.
        if (status != CaptureStatus.NewFrame)
        {
            return now;
        }

        // The frame came late, so the rhythm starts again at the moment it came in.
        var arrivedAt = now - (long)(shrinkTime.TotalSeconds * Stopwatch.Frequency);
        return Math.Max(now, arrivedAt + interval);
    }

    private void Run()
    {
        try
        {
            using (_capture)
            {
                using var timer = new HighResolutionTimer();
                CaptureUntilStopped(timer);
            }
        }
        catch (Exception exception)
        {
            _onFailed(exception);
        }
    }

    private void CaptureUntilStopped(HighResolutionTimer timer)
    {
        var nextRound = Stopwatch.GetTimestamp();
        while (!_stopSignal.IsSet)
        {
            timer.WaitUntil(nextRound);
            var round = _session.CaptureNext();
            if (round.Status == CaptureStatus.Failed)
            {
                _stopSignal.Wait(round.RecoveryDelay);
                nextRound = Stopwatch.GetTimestamp();
                continue;
            }

            var interval = Stopwatch.Frequency / _framesPerSecond;
            nextRound = GetNextRound(nextRound, Stopwatch.GetTimestamp(), interval, round.Status, _capture.LastShrinkTime);
        }
    }
}
