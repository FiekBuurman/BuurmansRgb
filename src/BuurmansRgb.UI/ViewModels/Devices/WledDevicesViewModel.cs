using System.Collections.ObjectModel;
using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// The WLEDs on Apparaten: "WLED toevoegen" opens the small window (IWledDialogs), Weghalen on a
// card removes one. A reachable WLED is one of the devices, with its card among the lamps; one that
// does not answer is only in Unreachable, with a grey card. An engine from before WLED does not know
// these calls, so the link stays away (IsAvailable). A coordinator: MainViewModel loads it while
// connecting and calls Reload at WledDevicesChanged.
public sealed partial class WledDevicesViewModel : ObservableObject
{
    // Only reads, so it asks for no new still of the preview (MainViewModel.OnCallSucceeded).
    internal const string ReloadCall = "wled-reload";
    private const string RemoveCall = "wled-remove";

    private readonly EngineSession _session;
    private readonly IWledDialogs _dialogs;
    private readonly IWledFinder? _finder;

    // Counts WledDevicesChanged, so the list read while connecting does not replace a newer one.
    private int _changes;

    internal WledDevicesViewModel(EngineSession session, IWledDialogs? dialogs = null, IWledFinder? finder = null)
    {
        _session = session;
        _dialogs = dialogs ?? NoDialogs.Instance;
        _finder = finder;
    }

    public ObservableCollection<UnreachableWledItem> Unreachable { get; } = [];

    [ObservableProperty]
    public partial bool HasUnreachable { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial bool IsAvailable { get; private set; }

    internal async Task LoadAsync(IEngineApi api)
    {
        var changes = _changes;
        IReadOnlyList<WledDeviceInfo> wleds;
        try
        {
            wleds = await api.GetWledDevicesAsync();
        }
        catch (Exception exception) when (EngineRpc.IsUnknownToEngine(exception))
        {
            Clear();
            return;
        }

        IsAvailable = true;
        if (changes == _changes)
        {
            Show(wleds);
        }
    }

    // Read anew, as the event carries no list; the newest read wins in the call queue.
    internal void Reload()
    {
        _changes++;
        _session.Read(ReloadCall, api => api.GetWledDevicesAsync(), Show);
    }

    // Without the engine there is nothing to add to.
    internal void Clear()
    {
        _changes++;
        IsAvailable = false;
        Show([]);
    }

    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private void Add() => _dialogs.ShowAddWled(new WledAddViewModel(_session, _finder));

    // No question first: a WLED comes back with WLED toevoegen, and keeps its own settings.
    [RelayCommand]
    private void Remove(string? idOrHost)
    {
        if (string.IsNullOrEmpty(idOrHost))
        {
            return;
        }

        _session.Post((RemoveCall, idOrHost), api => api.RemoveWledAsync(idOrHost));
    }

    private void Show(IReadOnlyList<WledDeviceInfo> wleds)
    {
        Unreachable.Clear();
        foreach (var wled in wleds.Where(wled => !wled.IsReachable))
        {
            Unreachable.Add(UnreachableWledItem.For(wled));
        }

        HasUnreachable = Unreachable.Count > 0;
    }
}
