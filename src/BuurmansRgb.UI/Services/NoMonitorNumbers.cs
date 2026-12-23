namespace BuurmansRgb.UI.Services;

// Shows nothing, so a test never puts a number on a screen.
public sealed class NoMonitorNumbers : IMonitorNumbers
{
    public static NoMonitorNumbers Instance { get; } = new();

    private NoMonitorNumbers()
    {
    }

    public void Show(IReadOnlyList<string> monitorIds)
    {
    }
}
