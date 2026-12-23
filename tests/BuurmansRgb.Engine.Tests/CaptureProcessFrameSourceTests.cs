using BuurmansRgb.Core;
using BuurmansRgb.Engine.ScreenCapture;
using BuurmansRgb.Tests;
using Microsoft.Extensions.Time.Testing;

namespace BuurmansRgb.Engine.Tests;

public sealed class CaptureProcessFrameSourceTests : IDisposable
{
    private const int FramesPerSecond = 30;

    private static readonly ScreenMonitor Left = new("left", "Links", IsMain: true);
    private static readonly ScreenMonitor Right = new("right", "Rechts", IsMain: false);
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Blue = new(0, 0, 255);

    private readonly FakeCaptureProcessStarter _starter = new();
    private readonly FakeMonitorEvents _monitorEvents = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ScreenFrame _frame = new();
    private readonly CaptureProcessFrameSource _source;
    private volatile IReadOnlyList<ScreenMonitor>? _monitors = [Left, Right];

    public CaptureProcessFrameSourceTests() =>
        _source = new CaptureProcessFrameSource(_starter, _monitorEvents, () => _monitors, _time);

    public void Dispose() => _source.Dispose();

    [Fact]
    public void Monitors_WhenNothingIsFollowed_StartsNoProcess()
    {
        // Act
        var monitors = _source.Monitors;

        // Assert
        Assert.Equal([Left, Right], monitors);
        Assert.Equal(0, _starter.Attempts);
    }

    [Fact]
    public async Task Follow_WhenTwoMonitorsAreFollowed_CapturesBothInOneProcess()
    {
        // Act
        var process = await FollowAsync("left", "right");

        // Assert
        Assert.Equal(["follow\t30\t0=left\t1=right"], process.Lines);
        Assert.Single(_starter.Started);
    }

    [Fact]
    public async Task Follow_WhenTheMainMonitorIsFollowedTwice_CapturesItOnce()
    {
        // Act
        var process = await FollowAsync(ScreenMonitor.MainId, "left");

        // Assert
        Assert.Equal(["follow\t30\t0=left"], process.Lines);
    }

    [Fact]
    public async Task Follow_WhenTheMonitorsChange_KeepsTheProcess()
    {
        // Arrange
        var process = await FollowAsync("left");

        // Act
        _source.Follow(["right"], FramesPerSecond);

        // Assert
        await Eventually.TrueAsync(() => process.Lines.Contains("follow\t30\t1=right"));
        Assert.Single(_starter.Started);
        Assert.False(process.IsStopped);
    }

    [Fact]
    public async Task Follow_WhenTheMonitorsChange_LogsWhichMonitorHasWhichNumber()
    {
        // Arrange
        await FollowAsync("left");
        using var trace = new TraceCapture();

        // Act
        _source.Follow(["left", "right"], 17);

        // Assert
        await Eventually.TrueAsync(() =>
            trace.Messages.Contains("The capture process follows monitor 0 (Links), monitor 1 (Rechts) at 17 images per second."));
    }

    [Fact]
    public async Task Follow_WhenNothingIsFollowedAnymore_StopsTheProcess()
    {
        // Arrange
        var process = await FollowAsync("left");

        // Act
        _source.Follow([], FramesPerSecond);

        // Assert
        await Eventually.TrueAsync(() => process.IsStopped);
        _time.Advance(CaptureProcessFrameSource.MaximumRestartDelay);
        Assert.Equal(1, _starter.Attempts);
    }

    [Fact]
    public async Task Read_WhenAnImageCame_GivesItAgainToALaterReader()
    {
        // Arrange
        var process = await FollowAsync("left", "right");
        process.ShowImage(1, Blue);
        await ReadyAsync("right");
        var later = new ScreenFrame();

        // Act
        var status = _source.Read("right", later);

        // Assert
        Assert.Equal(ScreenFrameStatus.Ready, status);
        Assert.Equal(Blue, later.Pixels[0]);
        Assert.Equal(ScreenFrameStatus.Waiting, _source.Read("left", later));
    }

    [Fact]
    public async Task Read_WhenTheProcessCrashed_KeepsTheLastImage()
    {
        // Arrange
        var process = await FollowAsync("left");
        process.ShowImage(0, Red);
        await ReadyAsync("left");

        // Act
        process.Crash();
        await Eventually.TrueAsync(() => process.IsStopped);

        // Assert
        Assert.Equal(ScreenFrameStatus.Ready, _source.Read("left", _frame));
    }

    [Fact]
    public async Task Crash_WhenItKeepsHappening_StartsAgainAfterLongerAndLongerWaits()
    {
        // Arrange
        await FollowAsync("left");

        foreach (var seconds in new[] { 1, 2, 4 })
        {
            var attempts = _starter.Attempts;

            // Act
            await CrashAsync();

            // Assert
            _time.Advance(TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(1));
            await Task.Delay(50, TestCancellation.Ct);
            Assert.Equal(attempts, _starter.Attempts);
            _time.Advance(TimeSpan.FromMilliseconds(1));
            await Eventually.TrueAsync(() => _starter.Attempts == attempts + 1);
            await Eventually.TrueAsync(() => _starter.Started.Last().Lines.Contains("follow\t30\t0=left"));
        }
    }

    [Fact]
    public async Task Crash_WhenItRanWellForALongTime_WaitsShortlyAgain()
    {
        // Arrange
        await FollowAsync("left");
        await CrashAsync();
        await RestartAsync(CaptureProcessFrameSource.FirstRestartDelay);
        _time.Advance(CaptureProcessFrameSource.HealthyPeriod);

        // Act
        await CrashAsync();

        // Assert
        await RestartAsync(CaptureProcessFrameSource.FirstRestartDelay);
    }

    [Fact]
    public async Task Follow_WhenTheProcessCannotStart_TriesAgainLater()
    {
        // Arrange
        _starter.CanStart = false;
        using var trace = new TraceCapture();
        _source.Follow(["left"], FramesPerSecond);
        await Eventually.TrueAsync(() => trace.Messages.Any(message => message.Contains("starts again in 1 s", StringComparison.Ordinal)));
        _starter.CanStart = true;

        // Act
        _time.Advance(CaptureProcessFrameSource.FirstRestartDelay);

        // Assert
        await Eventually.TrueAsync(() => _starter.Started.Count == 1);
    }

    [Fact]
    public async Task Frames_WhenTheyAreNotAnImage_StopsThatProcess()
    {
        // Arrange
        var process = await FollowAsync("left");

        // Act
        process.SendBytes(new byte[64]);

        // Assert
        await Eventually.TrueAsync(() => process.IsStopped);
        await RestartAsync(CaptureProcessFrameSource.FirstRestartDelay);
    }

    [Fact]
    public async Task MonitorEvents_WhenAFollowedMonitorGoesAndComesBack_FollowsItAgain()
    {
        // Arrange
        var process = await FollowAsync("right");
        process.ShowImage(0, Blue);
        await ReadyAsync("right");
        var changes = 0;
        _source.MonitorsChanged += () => Interlocked.Increment(ref changes);

        // Act
        _monitors = [Left];
        _monitorEvents.Raise();
        await Eventually.TrueAsync(() => process.IsStopped);
        var statusWithoutMonitor = _source.Read("right", _frame);
        _monitors = [Left, Right];
        _monitorEvents.Raise();

        // Assert
        await Eventually.TrueAsync(() => _starter.Started.Count == 2);
        Assert.Equal(ScreenFrameStatus.MonitorMissing, statusWithoutMonitor);
        Assert.Equal(ScreenFrameStatus.Waiting, _source.Read("right", _frame));
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task MonitorEvents_WhenWindowsDoesNotTellTheMonitors_KeepsTheKnownOnes()
    {
        // Arrange
        var process = await FollowAsync("left");

        // Act
        _monitors = null;
        _monitorEvents.Raise();
        await Task.Delay(50, TestCancellation.Ct);

        // Assert
        Assert.Equal([Left, Right], _source.Monitors);
        Assert.False(process.IsStopped);
    }

    [Fact]
    public async Task Follow_WhenTheMonitorIsNotThere_LooksForItAgainLater()
    {
        // Arrange
        _monitors = [Left];
        _source.Follow(["right"], FramesPerSecond);
        await Eventually.TrueAsync(() => _source.Read("right", _frame) == ScreenFrameStatus.MonitorMissing);
        await Task.Delay(50, TestCancellation.Ct);
        _monitors = [Left, Right];

        // Act
        _time.Advance(CaptureProcessFrameSource.MissingMonitorDelay);

        // Assert
        await Eventually.TrueAsync(() => _starter.Started.Count == 1);
    }

    [Fact]
    public async Task Dispose_WhenTheProcessRuns_StopsItAndStartsNoOther()
    {
        // Arrange
        var process = await FollowAsync("left");

        // Act
        _source.Dispose();
        _source.Follow(["right"], FramesPerSecond);
        await Task.Delay(50, TestCancellation.Ct);

        // Assert
        Assert.True(process.IsStopped);
        Assert.False(_monitorEvents.HasListeners);
        Assert.Equal(1, _starter.Attempts);
    }

    private async Task<FakeCaptureProcess> FollowAsync(params string[] monitorIds)
    {
        _source.Follow(monitorIds, FramesPerSecond);
        await Eventually.TrueAsync(() => _starter.Started.Any(process => !process.Lines.IsEmpty));
        return _starter.Started.Last();
    }

    private Task ReadyAsync(string monitorId) =>
        Eventually.TrueAsync(() => _source.Read(monitorId, _frame) == ScreenFrameStatus.Ready);

    private async Task CrashAsync()
    {
        using var trace = new TraceCapture();
        _starter.Started.Last().Crash();
        await Eventually.TrueAsync(() => trace.Messages.Any(message => message.Contains("starts again in", StringComparison.Ordinal)));
    }

    private async Task RestartAsync(TimeSpan delay)
    {
        var attempts = _starter.Attempts;
        _time.Advance(delay);
        await Eventually.TrueAsync(() => _starter.Attempts == attempts + 1);
    }
}
