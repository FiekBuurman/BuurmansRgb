using BuurmansRgb.Core;

namespace BuurmansRgb.Tests;

internal sealed class FakeScreenFrameSource : IScreenFrameSource
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, ScreenFrame> _frames = [];
    private long _timestamp;

    public event Action? MonitorsChanged;

    public IReadOnlyList<ScreenMonitor> Monitors { get; private set; } =
        [new("left", "Links", IsMain: true), new("right", "Rechts", IsMain: false)];

    public IReadOnlyList<string> Followed { get; private set; } = [];

    public int FramesPerSecond { get; private set; }

    public int FollowCalls { get; private set; }

    public void Follow(IReadOnlyCollection<string> monitorIds, int framesPerSecond)
    {
        Followed = [.. monitorIds.Order()];
        FramesPerSecond = framesPerSecond;
        FollowCalls++;
    }

    public ScreenFrameStatus Read(string monitorId, ScreenFrame frame)
    {
        lock (_gate)
        {
            var monitor = Find(monitorId);
            if (monitor is null)
            {
                return ScreenFrameStatus.MonitorMissing;
            }

            if (!_frames.TryGetValue(monitor.Id, out var latest))
            {
                return ScreenFrameStatus.Waiting;
            }

            if (latest.Timestamp != frame.Timestamp)
            {
                latest.CopyTo(frame);
            }

            return ScreenFrameStatus.Ready;
        }
    }

    public void Show(string monitorId, RgbColor color) => Show(monitorId, 16, 9, (_, _) => color);

    public void Show(string monitorId, int width, int height, Func<int, int, RgbColor> pixel)
    {
        lock (_gate)
        {
            var frame = new ScreenFrame();
            var pixels = frame.Resize(width, height, ++_timestamp);
            for (var index = 0; index < pixels.Length; index++)
            {
                pixels[index] = pixel(index % width, index / width);
            }

            _frames[monitorId] = frame;
        }
    }

    public void Forget(string monitorId)
    {
        lock (_gate)
        {
            _frames.Remove(monitorId);
        }
    }

    public void SetMonitors(params ScreenMonitor[] monitors)
    {
        lock (_gate)
        {
            Monitors = monitors;
        }

        MonitorsChanged?.Invoke();
    }

    // Without LINQ, so a frame allocates nothing here either.
    private ScreenMonitor? Find(string monitorId)
    {
        for (var index = 0; index < Monitors.Count; index++)
        {
            var monitor = Monitors[index];
            if (monitorId == ScreenMonitor.MainId ? monitor.IsMain : monitor.Id == monitorId)
            {
                return monitor;
            }
        }

        return null;
    }
}
