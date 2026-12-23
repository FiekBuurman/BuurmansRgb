using System.Collections.Concurrent;
using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;
using BuurmansRgb.Screen.Protocol;
using BuurmansRgb.Tests;

namespace BuurmansRgb.Screen.Tests.Capture;

public sealed class CaptureHostTests
{
    private readonly ConcurrentDictionary<string, FakeMonitorCapture> _captures = new();
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly MemoryStream _output = new();

    [Fact]
    public void Run_WhenTheInputIsClosed_StopsEveryCapture()
    {
        using (var host = CreateHost("follow\t30\t0=left\t1=right"))
        {
            Assert.True(host.Run());
        }

        Assert.Equal(["left", "right"], _captures.Keys.Order());
        Assert.All(_captures.Values, capture => Assert.True(capture.IsDisposed));
    }

    [Fact]
    public void Run_WhenAMonitorIsNoLongerFollowed_StopsOnlyThatOne()
    {
        using var host = CreateHost("follow\t30\t0=left\t1=right\nfollow\t60\t1=right");

        host.Run();

        Assert.True(_captures["left"].IsDisposed);
        Assert.False(_captures["right"].IsDisposed);
    }

    [Fact]
    public void Run_WhenTheCommandIsUnknown_Refuses()
    {
        using var host = CreateHost("dance");

        Assert.False(host.Run());
        Assert.Equal(["The capture process got a command it does not know."], _lines);
    }

    [Fact]
    public async Task Run_WhenACaptureFails_WritesTheReasonWithTheNumberOfThatMonitor()
    {
        using var host = CreateHost(
            "follow\t30\t4=left",
            capture => capture.ThenFails(CaptureStep.OpenDuplication, FakeMonitorCapture.AccessDenied));

        host.Run();

        await Eventually.TrueAsync(() => !_lines.IsEmpty);
        Assert.Equal(["Monitor 4: OpenDuplication failed with E_ACCESSDENIED (0x80070005)."], _lines);
    }

    [Fact]
    public async Task Run_WhenAnImageComes_WritesItWithTheSlotOfTheMonitor()
    {
        using var host = CreateHost("follow\t30\t4=left", capture => capture.ThenShows(TestColors.Orange));

        host.Run();
        await Eventually.TrueAsync(() => _captures["left"].Calls.Count > 1);

        var message = _output.ToArray();
        Assert.True(FrameHeader.TryRead(message, out var header));
        Assert.Equal((4, 2, 2), (header.Slot, header.Width, header.Height));
        var frame = new ScreenFrame();
        FrameMessage.ReadPixels(header, message.AsSpan(FrameHeader.Length), frame);
        Assert.All(frame.Pixels.ToArray(), pixel => Assert.Equal(TestColors.Orange, pixel));
    }

    private CaptureHost CreateHost(string input, Action<FakeMonitorCapture>? prepare = null)
    {
        return new CaptureHost(new StringReader(input), _output, _lines.Enqueue, Open, exception => Assert.Fail(exception.Message));

        FakeMonitorCapture Open(string monitor)
        {
            var capture = new FakeMonitorCapture();
            prepare?.Invoke(capture);
            _captures[monitor] = capture;
            return capture;
        }
    }
}
