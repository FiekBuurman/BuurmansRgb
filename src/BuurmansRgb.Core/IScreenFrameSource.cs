namespace BuurmansRgb.Core;

// Every member is safe from any thread. Follow never waits for the capture, so it may be called
// under a lock.
public interface IScreenFrameSource
{
    IReadOnlyList<ScreenMonitor> Monitors { get; }

    event Action? MonitorsChanged;

    // Captures exactly these monitors from now on; none stops the capture.
    void Follow(IReadOnlyCollection<string> monitorIds, int framesPerSecond);

    // Copies the latest image into frame, unless frame already holds it.
    ScreenFrameStatus Read(string monitorId, ScreenFrame frame);
}
