using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Loop;
using BuurmansRgb.Core;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class ChangedMonitorNumberTests
{
    private const string Left = "left";
    private const string Right = "right";

    private readonly FakeDisplays _displays = new();
    private readonly CaptureSession _leftSession;
    private readonly CaptureSession _rightSession;
    private RgbColor _leftColor;
    private RgbColor _rightColor;

    public ChangedMonitorNumberTests()
    {
        _displays.Place(Left, adapter: 0, number: 1, TestColors.Red);
        _displays.Place(Right, adapter: 0, number: 2, TestColors.Blue);
        var log = new MonitorLog(0, _ => { }, TimeProvider.System);
        _leftSession = new CaptureSession(_displays.Open(Left), log, frame => _leftColor = frame.Pixels[0]);
        _rightSession = new CaptureSession(_displays.Open(Right), log, frame => _rightColor = frame.Pixels[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void CaptureNext_WhenTheNumbersSwappedAtTheLoss_KeepsFollowingTheSameMonitor(int newAdapterOfRight)
    {
        CaptureBoth();
        _displays.Place(Left, adapter: 0, number: 2, TestColors.Red);
        _displays.Place(Right, newAdapterOfRight, number: 1, TestColors.Blue);
        _displays.LoseAccess();

        var lost = CaptureBoth();
        var recovered = CaptureBoth();

        Assert.Equal([CaptureStatus.Failed, CaptureStatus.Failed], lost);
        Assert.Equal([CaptureStatus.NewFrame, CaptureStatus.NewFrame], recovered);
        Assert.Equal((TestColors.Red, TestColors.Blue), (_leftColor, _rightColor));
    }

    [Fact]
    public void CaptureNext_WhenTheNumbersSwapAfterTheFirstRetry_FollowsTheSameMonitorAfterTheNextLoss()
    {
        CaptureBoth();
        _displays.LoseAccess();
        CaptureBoth();
        CaptureBoth();
        _displays.Place(Left, adapter: 0, number: 2, TestColors.Red);
        _displays.Place(Right, adapter: 0, number: 1, TestColors.Blue);
        _displays.LoseAccess();

        CaptureBoth();
        CaptureBoth();

        Assert.Equal((TestColors.Red, TestColors.Blue), (_leftColor, _rightColor));
    }

    private CaptureStatus[] CaptureBoth() => [_leftSession.CaptureNext().Status, _rightSession.CaptureNext().Status];
}
