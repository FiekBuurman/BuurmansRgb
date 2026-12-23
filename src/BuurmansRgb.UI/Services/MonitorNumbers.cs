using System.Windows.Threading;
using BuurmansRgb.Screen.Monitors;
using BuurmansRgb.UI.Views;

namespace BuurmansRgb.UI.Services;

// Reads where the monitors are at every click, as they can have moved since the last one.
public sealed class MonitorNumbers : IMonitorNumbers, IDisposable
{
    internal static readonly TimeSpan ShowTime = TimeSpan.FromSeconds(4);

    private readonly Func<IReadOnlyList<string>, IReadOnlyList<MonitorNumberPlace>> _findPlaces;
    private readonly Func<MonitorNumberPlace, IDisposable> _open;
    private readonly DispatcherTimer _timer;
    private readonly List<IDisposable> _windows = [];

    public MonitorNumbers()
        : this(FindPlaces, OpenWindow, ShowTime)
    {
    }

    internal MonitorNumbers(Func<IReadOnlyList<string>, IReadOnlyList<MonitorNumberPlace>> findPlaces, Func<MonitorNumberPlace, IDisposable> open, TimeSpan showTime)
    {
        _findPlaces = findPlaces;
        _open = open;
        _timer = new DispatcherTimer { Interval = showTime };
        _timer.Tick += (_, _) => Close();
    }

    public void Show(IReadOnlyList<string> monitorIds)
    {
        Close();
        // Before the windows open, so they also go away when one of them fails.
        _timer.Start();
        foreach (var place in _findPlaces(monitorIds))
        {
            _windows.Add(_open(place));
        }
    }

    public void Dispose() => Close();

    private static IReadOnlyList<MonitorNumberPlace> FindPlaces(IReadOnlyList<string> monitorIds) =>
        MonitorNumberPlace.Of(monitorIds, DisplayTargetReader.GetTargets() ?? [], DisplayAreaReader.Find);

    private static MonitorNumberWindow OpenWindow(MonitorNumberPlace place)
    {
        var window = new MonitorNumberWindow(place);
        window.Show();
        return window;
    }

    private void Close()
    {
        _timer.Stop();
        foreach (var window in _windows)
        {
            window.Dispose();
        }

        _windows.Clear();
    }
}
