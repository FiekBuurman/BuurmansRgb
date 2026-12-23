using BuurmansRgb.Engine.ScreenCapture;

namespace BuurmansRgb.Engine.Tests;

internal sealed class FakeMonitorEvents : IMonitorEvents
{
    public event Action? Changed;

    public bool HasListeners => Changed is not null;

    public void Raise() => Changed?.Invoke();
}
