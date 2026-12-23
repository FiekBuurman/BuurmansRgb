using System.Diagnostics;
using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Loop;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class CaptureLoopTests
{
    private const int FramesPerSecond = 60;
    private static readonly long Interval = Stopwatch.Frequency / 10;

    private readonly FakeMonitorCapture _capture = new();
    private readonly MonitorLog _log = new(0, _ => { }, TimeProvider.System);

    [Fact]
    public void GetNextRound_WhenRoundWasOnTime_KeepsTheRhythm()
    {
        var next = CaptureLoop.GetNextRound(1000, 1001, Interval, CaptureStatus.NewFrame, TimeSpan.Zero);

        Assert.Equal(1000 + Interval, next);
    }

    [Fact]
    public void GetNextRound_WhenNothingCame_AsksAgainAtOnce()
    {
        var now = 1000 + (Interval * 2);

        var next = CaptureLoop.GetNextRound(1000, now, Interval, CaptureStatus.Unchanged, TimeSpan.Zero);

        Assert.Equal(now, next);
    }

    [Fact]
    public void GetNextRound_WhenFrameCameLate_CountsFromTheFrame()
    {
        var now = 1000 + (Interval * 2);

        var next = CaptureLoop.GetNextRound(1000, now, Interval, CaptureStatus.NewFrame, TimeSpan.FromMilliseconds(20));

        Assert.Equal(now + (Interval * 8 / 10), next);
    }

    [Fact]
    public async Task Start_WhenTheCaptureThrows_ReportsItAndClosesTheCapture()
    {
        var failure = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        _capture.ThenThrows(new InvalidOperationException("broken"));
        using var loop = new CaptureLoop(_capture, _log, FramesPerSecond, _ => { }, failure.SetResult);

        loop.Start();

        var exception = await failure.Task.WaitAsync(TestTimeouts.Long, TestCancellation.Ct);
        Assert.Equal("broken", exception.Message);
        Assert.True(_capture.IsDisposed);
    }

    [Fact]
    public async Task Dispose_WhenWaitingToRecover_StopsAtOnce()
    {
        _capture.ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied);
        var loop = new CaptureLoop(_capture, _log, FramesPerSecond, _ => { }, _ => { });
        loop.Start();
        await Eventually.TrueAsync(() => _capture.Calls.Contains("Close"));
        var startedAt = Stopwatch.GetTimestamp();

        loop.Dispose();

        Assert.True(_capture.IsDisposed);
        Assert.True(Stopwatch.GetElapsedTime(startedAt) < RecoveryPolicy.AccessDeniedDelay);
    }

    [Fact]
    public async Task Dispose_WhenTheCaptureHangs_StopsWaitingAfterTheTimeout()
    {
        using var release = new ManualResetEvent(false);
        _capture.ThenHangs(release);
        var stopTimeout = TimeSpan.FromMilliseconds(300);
        var loop = new CaptureLoop(_capture, _log, FramesPerSecond, _ => { }, _ => { }, stopTimeout);
        loop.Start();
        await Eventually.TrueAsync(() => !_capture.Calls.IsEmpty);
        var startedAt = Stopwatch.GetTimestamp();

        loop.Dispose();

        var elapsed = Stopwatch.GetElapsedTime(startedAt);
        var isStillOpen = !_capture.IsDisposed;
        release.Set();
        await Eventually.TrueAsync(() => _capture.IsDisposed);
        Assert.True(isStillOpen);
        Assert.InRange(elapsed, stopTimeout * 0.8, CaptureLoop.DefaultStopTimeout * 0.8);
    }
}
