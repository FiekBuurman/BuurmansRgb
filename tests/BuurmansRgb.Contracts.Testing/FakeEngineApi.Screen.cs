using BuurmansRgb.Core;

namespace BuurmansRgb.Contracts.Testing;

// The monitors of the screen effect, and the layouts the app sent.
public sealed partial class FakeEngineApi
{
    public event EventHandler? ScreenMonitorsChanged;

    public bool HasScreenMonitorsSubscribers => ScreenMonitorsChanged is not null;

    public IReadOnlyList<ScreenMonitor> ScreenMonitors { get; set; } = [];

    public Dictionary<string, ScreenLayout> ScreenLayouts { get; } = [];

    // Off: like an engine before the screen effect.
    public bool KnowsScreen { get; set; } = true;

    public void RaiseScreenMonitorsChanged() => ScreenMonitorsChanged?.Invoke(this, EventArgs.Empty);

    public Task<IReadOnlyList<ScreenMonitor>> GetScreenMonitorsAsync(CancellationToken ct = default) =>
        KnowsScreen
            ? Task.FromResult(ScreenMonitors)
            : Task.FromException<IReadOnlyList<ScreenMonitor>>(MethodNotFound(nameof(GetScreenMonitorsAsync)));
}
