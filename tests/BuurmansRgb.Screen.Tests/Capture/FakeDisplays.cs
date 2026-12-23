using BuurmansRgb.Capture;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;

namespace BuurmansRgb.Screen.Tests.Capture;

// Monitors that Windows can give another number or adapter. A capture keeps the output it opened
// until it is closed, so it shows whatever monitor is on that output now.
internal sealed class FakeDisplays
{
    private readonly Dictionary<string, (Output Output, RgbColor Color)> _monitors = [];
    private readonly List<Monitor> _captures = [];

    public void Place(string devicePath, int adapter, int number, RgbColor color)
    {
        _monitors[devicePath] = (new Output(adapter, number), color);
    }

    public void LoseAccess()
    {
        foreach (var capture in _captures)
        {
            capture.IsLost = true;
        }
    }

    public IMonitorCapture Open(string devicePath)
    {
        var capture = new Monitor(this, devicePath);
        _captures.Add(capture);
        return capture;
    }

    private sealed record Output(int Adapter, int Number);

    private sealed class Monitor(FakeDisplays displays, string devicePath) : IMonitorCapture
    {
        private Output? _opened;
        private long _timestamp;

        public bool IsLost { get; set; }

        public CaptureFailure LastFailure { get; private set; }

        public TimeSpan LastShrinkTime => TimeSpan.Zero;

        public DuplicationMethod LastMethod => DuplicationMethod.DuplicateOutput1;

        public CaptureStatus Capture(TimeSpan timeout, ScreenFrame frame)
        {
            if (IsLost)
            {
                IsLost = false;
                LastFailure = new CaptureFailure(CaptureStep.AcquireFrame, FakeMonitorCapture.AccessLost);
                return CaptureStatus.Failed;
            }

            _opened ??= displays._monitors[devicePath].Output;
            var shown = displays._monitors.Values.Single(monitor => monitor.Output == _opened);
            frame.Resize(2, 2, ++_timestamp).Fill(shown.Color);
            return CaptureStatus.NewFrame;
        }

        public void Close() => _opened = null;

        public void Dispose() => Close();
    }
}
