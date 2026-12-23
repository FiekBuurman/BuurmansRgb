using System.Collections.Concurrent;
using BuurmansRgb.Engine.ScreenCapture;

namespace BuurmansRgb.Engine.Tests;

internal sealed class FakeCaptureProcessStarter : ICaptureProcessStarter
{
    private volatile int _attempts;

    public ConcurrentQueue<FakeCaptureProcess> Started { get; } = [];

    public int Attempts => _attempts;

    public bool CanStart { get; set; } = true;

    public ICaptureProcess? Start()
    {
        FakeCaptureProcess? process = null;
        if (CanStart)
        {
            process = new FakeCaptureProcess();
            Started.Enqueue(process);
        }

        Interlocked.Increment(ref _attempts);
        return process;
    }
}
