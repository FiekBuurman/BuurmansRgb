using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Loop;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class CaptureSessionTests
{
    private readonly FakeMonitorCapture _capture = new();
    private readonly List<RgbColor> _published = [];
    private readonly CaptureSession _session;

    public CaptureSessionTests()
    {
        var log = new MonitorLog(0, _ => { }, TimeProvider.System);
        _session = new CaptureSession(_capture, log, frame => _published.Add(frame.Pixels[0]));
    }

    [Fact]
    public void CaptureNext_WhenAccessIsLostOnce_OpensAgainAtOnce()
    {
        _capture.ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost).ThenShows(TestColors.Red);

        var lost = _session.CaptureNext();
        var recovered = _session.CaptureNext();

        Assert.Equal(new CaptureRound(CaptureStatus.Failed, TimeSpan.Zero), lost);
        Assert.Equal(CaptureStatus.NewFrame, recovered.Status);
        Assert.Equal(["Capture", "Close", "Capture"], _capture.Calls);
        Assert.Equal([TestColors.Red], _published);
    }

    [Fact]
    public void CaptureNext_WhenAccessKeepsGettingLost_WaitsLongerEveryTime()
    {
        const int attempts = 7;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            _capture.ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost);
        }

        var delays = Enumerable.Range(0, attempts).Select(_ => _session.CaptureNext().RecoveryDelay.TotalMilliseconds);

        Assert.Equal([0, 100, 200, 400, 800, 1000, 1000], delays);
    }

    [Fact]
    public void CaptureNext_WhenOnlyATimeOutCameInBetween_KeepsCountingTheFailures()
    {
        _capture
            .ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost)
            .ThenStandsStill()
            .ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost);

        _session.CaptureNext();
        _session.CaptureNext();
        var secondLoss = _session.CaptureNext();

        Assert.Equal(RecoveryPolicy.FirstLostDelay, secondLoss.RecoveryDelay);
    }

    [Fact]
    public void CaptureNext_WhenAnImageCameInBetween_StartsCountingAgain()
    {
        _capture
            .ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost)
            .ThenShows(TestColors.Red)
            .ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost);

        _session.CaptureNext();
        _session.CaptureNext();
        var secondLoss = _session.CaptureNext();

        Assert.Equal(TimeSpan.Zero, secondLoss.RecoveryDelay);
    }

    [Fact]
    public void CaptureNext_WhenAccessIsDenied_WaitsAndOpensEverythingAgain()
    {
        _capture.ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied);

        var round = _session.CaptureNext();

        Assert.Equal(RecoveryPolicy.AccessDeniedDelay, round.RecoveryDelay);
        Assert.Equal("Close", _capture.Calls.Last());
    }

    [Theory]
    [InlineData(FakeMonitorCapture.DeviceRemoved)]
    [InlineData(FakeMonitorCapture.MonitorNotFound)]
    public void CaptureNext_WhenTheDeviceOrMonitorIsGone_OpensEverythingAgain(int errorCode)
    {
        _capture
            .ThenFails(CaptureStep.AcquireFrame, errorCode)
            .ThenFails(CaptureStep.FindMonitor, FakeMonitorCapture.MonitorNotFound)
            .ThenShows(TestColors.Green);

        var rounds = Enumerable.Range(0, 3).Select(_ => _session.CaptureNext()).ToList();

        Assert.Equal(RecoveryPolicy.DefaultDelay, rounds[0].RecoveryDelay);
        Assert.Equal(["Capture", "Close", "Capture", "Close", "Capture"], _capture.Calls);
        Assert.Equal([TestColors.Green], _published);
    }

    [Fact]
    public void CaptureNext_WhenTheScreenStandsStill_PublishesNothing()
    {
        _capture.ThenStandsStill();

        _session.CaptureNext();

        Assert.Empty(_published);
    }
}
