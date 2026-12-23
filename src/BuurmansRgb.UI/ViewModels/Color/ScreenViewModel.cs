using System.Collections.ObjectModel;
using BuurmansRgb.Contracts;
using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// The effect Scherm in card 4 on Kleur: the monitor the WLED follows, and the message when that
// monitor is not there. MainViewModel loads it while connecting, calls Reload at
// ScreenMonitorsChanged, shows the layout of the chosen device and sends a changed one.
public sealed partial class ScreenViewModel : ObservableObject
{
    // Only reads, so it asks for no new still of the preview (MainViewModel.OnCallSucceeded).
    internal const string ReloadCall = "screen-monitors-reload";

    private readonly EngineSession _session;
    private readonly IMonitorNumbers _numbers;
    private readonly ReentrancyGuard _syncing = new();

    // Null until the engine told them, so no monitor is called missing before.
    private IReadOnlyList<ScreenMonitor>? _connected;

    // Counts ScreenMonitorsChanged, so the list read while connecting does not replace a newer one.
    private int _changes;

    internal ScreenViewModel(EngineSession session, IMonitorNumbers? numbers = null)
    {
        _session = session;
        _numbers = numbers ?? NoMonitorNumbers.Instance;
        Editor = new ScreenLayoutEditorViewModel();
        Editor.LayoutChanged += (_, layout) => LayoutChanged?.Invoke(this, layout);
        ShowMonitors();
    }

    public event EventHandler<ScreenLayout>? LayoutChanged;

    // Holds the layout, of which the monitor chosen here is a part.
    public ScreenLayoutEditorViewModel Editor { get; }

    public ObservableCollection<MonitorOption> Monitors { get; } = [];

    [ObservableProperty]
    public partial MonitorOption? SelectedMonitor { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissingMonitor))]
    public partial string? MissingMonitorText { get; private set; }

    public bool HasMissingMonitor => MissingMonitorText is not null;

    private ScreenLayout Layout => Editor.Layout;

    private bool HasConnectedMonitors => _connected is { Count: > 0 };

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

    internal void Show(ScreenLayout layout, int ledCount)
    {
        Editor.Show(layout, ledCount);
        ShowMonitors();
    }

    // The same numbers as in the names of the choice.
    [RelayCommand(CanExecute = nameof(HasConnectedMonitors))]
    private void ShowMonitorNumbers() => _numbers.Show([.. (_connected ?? []).Select(monitor => monitor.Id)]);

    partial void OnSelectedMonitorChanged(MonitorOption? value)
    {
        if (_syncing.IsActive || value is null || value.Id == Layout.MonitorId)
        {
            return;
        }

        Editor.Change(Layout with { MonitorId = value.Id, MonitorName = value.Name });
        ShowMissingMonitor();
    }

    private void ShowConnected(IReadOnlyList<ScreenMonitor>? monitors)
    {
        _connected = monitors;
        ShowMonitorNumbersCommand.NotifyCanExecuteChanged();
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

            SelectedMonitor = Monitors.First(option => option.Id == Layout.MonitorId);
        });
        ShowMissingMonitor();
    }

    // A chosen monitor that is not in the list has an option too, so the choice is never empty.
    private List<MonitorOption> OptionsNow()
    {
        var connected = (_connected ?? [])
            .Select((monitor, index) => (Monitor: monitor, NumberedName: UiText.Format(Strings.ScreenMonitorNumbered, index + 1, monitor.Name)))
            .ToList();
        var main = connected.Find(option => option.Monitor.IsMain).NumberedName;
        List<MonitorOption> options =
        [
            new(ScreenMonitor.MainId, null, main is null ? Strings.ScreenMonitorMain : UiText.Format(Strings.ScreenMonitorMainNamed, main)),
            .. connected.Select(option => new MonitorOption(option.Monitor.Id, option.Monitor.Name, option.NumberedName)),
        ];
        if (!options.Exists(option => option.Id == Layout.MonitorId))
        {
            options.Add(new MonitorOption(Layout.MonitorId, Layout.MonitorName, Layout.MonitorName ?? Strings.ScreenMonitorUnknown));
        }

        return options;
    }

    private void ShowMissingMonitor()
    {
        var isMissing = _connected is not null
            && Layout.MonitorId != ScreenMonitor.MainId
            && !_connected.Any(monitor => monitor.Id == Layout.MonitorId);
        MissingMonitorText = isMissing ? UiText.Format(Strings.ScreenMonitorMissing, Layout.MonitorName ?? Strings.ScreenMonitorUnknown) : null;
    }
}
