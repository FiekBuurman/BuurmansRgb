using Microsoft.Win32;

namespace BuurmansRgb.Engine.ScreenCapture;

// Like SystemPowerEvents: create this on the tray thread, which keeps pumping messages.
internal sealed class SystemMonitorEvents : IMonitorEvents, IDisposable
{
    public SystemMonitorEvents() => SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

    public event Action? Changed;

    public void Dispose() => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Changed?.Invoke();
}
