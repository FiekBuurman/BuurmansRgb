using System.Collections.Concurrent;
using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;

namespace BuurmansRgb.Screen.Tests.Capture;

internal sealed class FakeMonitorCapture : IMonitorCapture
{
    public const int AccessLost = unchecked((int)0x887A0026);
    public const int AccessDenied = unchecked((int)0x80070005);
    public const int DeviceRemoved = unchecked((int)0x887A0005);
    public const int MonitorNotFound = unchecked((int)0x887A0002);

    private readonly ConcurrentQueue<Func<ScreenFrame, CaptureStatus>> _rounds = new();
    private long _timestamp;

    public CaptureFailure LastFailure { get; private set; }

    public TimeSpan LastShrinkTime => TimeSpan.Zero;

    public DuplicationMethod LastMethod => DuplicationMethod.DuplicateOutput1;

    public ConcurrentQueue<string> Calls { get; } = new();

    public bool IsDisposed { get; private set; }

    public FakeMonitorCapture ThenShows(RgbColor color)
    {
        _rounds.Enqueue(frame =>
        {
            frame.Resize(2, 2, ++_timestamp).Fill(color);
            return CaptureStatus.NewFrame;
        });
        return this;
    }

    public FakeMonitorCapture ThenStandsStill()
    {
        _rounds.Enqueue(_ => CaptureStatus.Unchanged);
        return this;
    }

    public FakeMonitorCapture ThenFails(CaptureStep step, int errorCode)
    {
        _rounds.Enqueue(_ =>
        {
            LastFailure = new CaptureFailure(step, errorCode);
            return CaptureStatus.Failed;
        });
        return this;
    }

    public FakeMonitorCapture ThenThrows(Exception exception)
    {
        _rounds.Enqueue(_ => throw exception);
        return this;
    }

    public FakeMonitorCapture ThenHangs(WaitHandle release)
    {
        _rounds.Enqueue(_ =>
        {
            release.WaitOne();
            return CaptureStatus.Unchanged;
        });
        return this;
    }

    public CaptureStatus Capture(TimeSpan timeout, ScreenFrame frame)
    {
        Calls.Enqueue(nameof(Capture));
        return _rounds.TryDequeue(out var round) ? round(frame) : CaptureStatus.Unchanged;
    }

    public void CloseDuplication() => Calls.Enqueue(nameof(CloseDuplication));

    public void Close() => Calls.Enqueue(nameof(Close));

    public void Dispose() => IsDisposed = true;
}
