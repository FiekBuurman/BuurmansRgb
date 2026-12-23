using BuurmansRgb.UI.Services;

namespace BuurmansRgb.UI.Tests;

internal sealed class FakeMonitorNumbers : IMonitorNumbers
{
    public List<IReadOnlyList<string>> Shown { get; } = [];

    public void Show(IReadOnlyList<string> monitorIds) => Shown.Add(monitorIds);
}
