using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Loop;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Screen.Tests.Capture;
using BuurmansRgb.Tests;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Screen.Tests.Logging;

public sealed class MonitorLogTests
{
    private const int UnknownError = unchecked((int)0x887A0099);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeMonitorCapture _capture = new();
    private readonly List<string> _lines = [];
    private readonly CaptureSession _session;

    public MonitorLogTests()
    {
        var log = new MonitorLog(1, _lines.Add, _time);
        _session = new CaptureSession(_capture, log, _ => { });
    }

    [Fact]
    public void CaptureNext_WhenImagesKeepComing_WritesOnlyTheFirst()
    {
        _capture.ThenShows(TestColors.Red).ThenStandsStill().ThenShows(TestColors.Blue);

        CaptureRounds(3);

        Assert.Equal(["Monitor 1: the first image came in, with DuplicateOutput1."], _lines);
    }

    [Fact]
    public void CaptureNext_WhenTheSameFailureRepeats_WritesItOnceAndTellsWhenItWorksAgain()
    {
        _capture
            .ThenShows(TestColors.Red)
            .ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied)
            .ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied)
            .ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied)
            .ThenShows(TestColors.Red);

        CaptureRounds(4);
        _time.Advance(TimeSpan.FromSeconds(6.5));
        CaptureRounds(1);

        Assert.Equal(
            [
                "Monitor 1: the first image came in, with DuplicateOutput1.",
                "Monitor 1: OpenDuplication failed with E_ACCESSDENIED (0x80070005).",
                "Monitor 1: images come in with DuplicateOutput1, after 3 failed attempts in 6.5 s.",
            ],
            _lines);
    }

    [Fact]
    public void CaptureNext_WhenTheReasonChanges_WritesTheNewReason()
    {
        _capture
            .ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost)
            .ThenFails(CaptureStep.FindMonitor, FakeMonitorCapture.MonitorNotFound)
            .ThenFails(CaptureStep.CreateDevice, UnknownError);

        CaptureRounds(3);

        Assert.Equal(
            [
                "Monitor 1: AcquireFrame failed with DXGI_ERROR_ACCESS_LOST (0x887A0026).",
                "Monitor 1: FindMonitor failed with DXGI_ERROR_NOT_FOUND (0x887A0002).",
                "Monitor 1: CreateDevice failed with 0x887A0099.",
            ],
            _lines);
    }

    [Fact]
    public void CaptureNext_WhenTheImageKeepsComingAndGoing_WritesALimitedNumberOfLines()
    {
        const int losses = 500;
        LoseAccess(losses);

        CaptureRounds(losses * 2);

        Assert.Equal((MonitorLog.MaximumLines * 2) + 1, _lines.Count);
        Assert.Single(_lines, line => line.Contains("left out until", StringComparison.Ordinal));
    }

    [Fact]
    public void CaptureNext_WhenLinesWereLeftOut_WritesTheStateOfThatMomentAfterThePeriod()
    {
        const int losses = MonitorLog.MaximumLines;
        LoseAccess(losses);
        _capture.ThenFails(CaptureStep.FindMonitor, FakeMonitorCapture.MonitorNotFound);
        CaptureRounds(losses * 2);
        _time.Advance(MonitorLog.Period);

        CaptureRounds(1);

        Assert.Equal("Monitor 1: FindMonitor failed with DXGI_ERROR_NOT_FOUND (0x887A0002).", _lines.Last());
    }

    [Fact]
    public void CaptureNext_WhenTheLogIsFullAndTheCaptureComesBack_WritesItAtOnceWithItsDuration()
    {
        // Arrange
        const int losses = MonitorLog.MaximumLines;
        LoseAccess(losses);
        CaptureRounds((losses * 2) - 1);
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        CaptureRounds(1);
        _time.Advance(MonitorLog.Period);
        _capture.ThenShows(TestColors.Blue).ThenShows(TestColors.Red);
        CaptureRounds(2);

        // Assert
        Assert.Equal("Monitor 1: images come in with DuplicateOutput1, after 1 failed attempts in 1.0 s.", _lines.Last());
    }

    [Fact]
    public void CaptureNext_WhenTheCaptureIsLostThirtyTimes_WritesEveryLossAndRecovery()
    {
        // Arrange
        const int losses = 30;
        LoseAccess(losses);

        // Act
        CaptureRounds(losses * 2);

        // Assert
        Assert.Equal(losses * 2, _lines.Count);
    }

    private void LoseAccess(int times)
    {
        for (var loss = 0; loss < times; loss++)
        {
            _capture.ThenFails(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost).ThenShows(TestColors.Red);
        }
    }

    private void CaptureRounds(int count)
    {
        for (var round = 0; round < count; round++)
        {
            _session.CaptureNext();
        }
    }
}
