using BuurmansRgb.Capture.Logging;
using BuurmansRgb.Capture.Loop;
using BuurmansRgb.Screen.Protocol;

namespace BuurmansRgb.Capture;

// Does what the engine asks over the input, until the engine closes it or is gone.
internal sealed class CaptureHost(
    TextReader input,
    Stream output,
    Action<string> writeLog,
    Func<string, IMonitorCapture> openMonitor,
    Action<Exception> onFailed) : IDisposable
{
    private readonly FrameWriter _writer = new(output);
    private readonly Dictionary<byte, FollowedMonitor> _monitors = [];

    // False when the engine sent something this process does not know.
    public bool Run()
    {
        while (input.ReadLine() is { } line)
        {
            if (!FollowCommand.TryParse(line, out var command))
            {
                writeLog("The capture process got a command it does not know.");
                return false;
            }

            Follow(command);
        }

        return true;
    }

    public void Dispose()
    {
        foreach (var monitor in _monitors.Values)
        {
            monitor.Loop.Dispose();
        }

        _monitors.Clear();
    }

    private void Follow(FollowCommand command)
    {
        foreach (var (slot, monitor) in _monitors)
        {
            if (command.Monitors.GetValueOrDefault(slot) != monitor.DevicePath)
            {
                monitor.Loop.Dispose();
                _monitors.Remove(slot);
            }
        }

        foreach (var (slot, devicePath) in command.Monitors)
        {
            if (_monitors.TryGetValue(slot, out var monitor))
            {
                monitor.Loop.FramesPerSecond = command.FramesPerSecond;
                continue;
            }

            var log = new MonitorLog(slot, writeLog, TimeProvider.System);
            var loop = new CaptureLoop(openMonitor(devicePath), log, command.FramesPerSecond, frame => _writer.Write(slot, frame), onFailed);
            _monitors.Add(slot, new FollowedMonitor(devicePath, loop));
            loop.Start();
        }
    }

    private sealed record FollowedMonitor(string DevicePath, CaptureLoop Loop);
}
