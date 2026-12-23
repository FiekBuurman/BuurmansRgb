using System.Windows.Threading;
using BuurmansRgb.Screen.Monitors;
using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

// With windows that are not there, so nothing covers a screen.
public sealed class MonitorNumbersTests
{
    private readonly List<string> _open = [];

    [Fact]
    public void Show_AfterTheShowTime_ClosesByItself() => Sta.Run(() =>
    {
        using var numbers = Create(TimeSpan.FromMilliseconds(50));

        numbers.Show(["main", "left"]);
        Assert.Equal(["1", "2"], _open);

        WaitUntil(() => _open.Count == 0);
    });

    [Fact]
    public void Show_WhileTheNumbersAreThere_ReplacesThem() => Sta.Run(() =>
    {
        using var numbers = Create(TimeSpan.FromMinutes(1));
        numbers.Show(["main", "left"]);

        numbers.Show(["main"]);

        Assert.Equal(["1"], _open);
    });

    [Fact]
    public void Show_WhenOneWindowFails_ClosesTheOthersByItself() => Sta.Run(() =>
    {
        using var numbers = Create(TimeSpan.FromMilliseconds(50), failingText: "2");

        Assert.Throws<InvalidOperationException>(() => numbers.Show(["main", "left"]));
        Assert.Equal(["1"], _open);

        WaitUntil(() => _open.Count == 0);
    });

    [Fact]
    public void Dispose_WhileTheNumbersAreThere_ClosesThem() => Sta.Run(() =>
    {
        var numbers = Create(TimeSpan.FromMinutes(1));
        numbers.Show(["main"]);

        numbers.Dispose();

        Assert.Empty(_open);
    });

    private MonitorNumbers Create(TimeSpan showTime, string? failingText = null) => new(
        ids => [.. ids.Select((_, index) => new MonitorNumberPlace($"{index + 1}", new DisplayArea(0, 0, 100, 100)))],
        place => place.Text == failingText ? throw new InvalidOperationException() : new FakeWindow(place.Text, _open),
        showTime);

    private static void WaitUntil(Func<bool> condition)
    {
        var frame = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        poll.Tick += (_, _) => frame.Continue = !condition() && DateTime.UtcNow < deadline;
        poll.Start();
        Dispatcher.PushFrame(frame);
        poll.Stop();
        Assert.True(condition());
    }

    private sealed class FakeWindow : IDisposable
    {
        private readonly string _text;
        private readonly List<string> _open;

        public FakeWindow(string text, List<string> open)
        {
            _text = text;
            _open = open;
            open.Add(text);
        }

        public void Dispose() => _open.Remove(_text);
    }
}
