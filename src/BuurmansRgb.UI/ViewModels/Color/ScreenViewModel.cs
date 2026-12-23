using System.Collections.ObjectModel;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BuurmansRgb.UI.ViewModels;

// The effect Scherm in card 4 on Kleur: the monitor the WLED follows, and the message when that
// monitor is not there. MainViewModel loads it while connecting, calls Reload at
// ScreenMonitorsChanged, shows the layout of the chosen device and sends a changed one.
public sealed partial class ScreenViewModel : ObservableObject
{
    // Only reads, so it asks for no new still of the preview (MainViewModel.OnCallSucceeded).
    internal const string ReloadCall = "screen-monitors-reload";

    private readonly EngineSession _session;
    private readonly ReentrancyGuard _syncing = new();

    private ScreenLayout _layout = ScreenLayout.Default;

    // Null until the engine told them, so no monitor is called missing before.
    private IReadOnlyList<ScreenMonitor>? _connected;

    // Counts ScreenMonitorsChanged, so the list read while connecting does not replace a newer one.
    private int _changes;

    internal ScreenViewModel(EngineSession session)
    {
        _session = session;
        ShowMonitors();
    }

    public event EventHandler<ScreenLayout>? LayoutChanged;

    public ObservableCollection<MonitorOption> Monitors { get; } = [];

    [ObservableProperty]
    public partial MonitorOption? SelectedMonitor { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissingMonitor))]
    public partial string? MissingMonitorText { get; private set; }

    public bool HasMissingMonitor => MissingMonitorText is not null;

    internal async Task LoadAsync(IEngineApi api)
    {
        var changes = _changes;
        IReadOnlyList<ScreenMonitor> monitors;
        try
        {
            monitors = await api.GetScreenMonitorsAsync();
        }
        catch (Exception exception) when (EngineRpc.IsUnknownToEngine(exception))
        {
            Clear();
            return;
        }

        if (changes == _changes)
        {
            ShowConnected(monitors);
        }
    }

    // Read anew, as the event carries no list; the newest read wins in the call queue.
    internal void Reload()
    {
        _changes++;
        _session.Read(ReloadCall, api => api.GetScreenMonitorsAsync(), ShowConnected);
    }

    internal void Clear()
    {
        _changes++;
        ShowConnected(null);
    }

    internal void Show(ScreenLayout layout)
    {
        _layout = layout;
        ShowMonitors();
    }

    partial void OnSelectedMonitorChanged(MonitorOption? value)
    {
        if (_syncing.IsActive || value is null || value.Id == _layout.MonitorId)
        {
            return;
        }

        _layout = _layout with { MonitorId = value.Id, MonitorName = value.Name };
        LayoutChanged?.Invoke(this, _layout);
        ShowMissingMonitor();
    }

    private void ShowConnected(IReadOnlyList<ScreenMonitor>? monitors)
    {
        _connected = monitors;
        ShowMonitors();
    }

    // The list is made anew only when it changes, so an open choice stays open.
    private void ShowMonitors()
    {
        var options = OptionsNow();
        _syncing.Run(() =>
        {
            if (!Monitors.SequenceEqual(options))
            {
                Monitors.Clear();
                foreach (var option in options)
                {
                    Monitors.Add(option);
                }
            }

            SelectedMonitor = Monitors.First(option => option.Id == _layout.MonitorId);
        });
        ShowMissingMonitor();
    }

    // A chosen monitor that is not in the list has an option too, so the choice is never empty.
    private List<MonitorOption> OptionsNow()
    {
        var connected = _connected ?? [];
        var main = connected.FirstOrDefault(monitor => monitor.IsMain);
        List<MonitorOption> options =
        [
            new(ScreenMonitor.MainId, null, main is null ? Strings.ScreenMonitorMain : UiText.Format(Strings.ScreenMonitorMainNamed, main.Name)),
            .. connected.Select(monitor => new MonitorOption(monitor.Id, monitor.Name, monitor.Name)),
        ];
        if (!options.Exists(option => option.Id == _layout.MonitorId))
        {
            options.Add(new MonitorOption(_layout.MonitorId, _layout.MonitorName, _layout.MonitorName ?? Strings.ScreenMonitorUnknown));
        }

        return options;
    }

    private void ShowMissingMonitor()
    {
        var isMissing = _connected is not null
            && _layout.MonitorId != ScreenMonitor.MainId
            && !_connected.Any(monitor => monitor.Id == _layout.MonitorId);
        MissingMonitorText = isMissing ? UiText.Format(Strings.ScreenMonitorMissing, _layout.MonitorName ?? Strings.ScreenMonitorUnknown) : null;
    }
}
