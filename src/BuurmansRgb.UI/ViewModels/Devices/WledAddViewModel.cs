using System.Diagnostics;
using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Resources;
using BuurmansRgb.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// The small window of "WLED toevoegen": an address and Toevoegen. The engine first asks the address
// for /json/info and only adds a WLED that answers (IEngineApi.AddWledAsync), so the message says
// what it found, "WLED-Bureau, 120 LED's", or why nothing was added. The window stays open after
// an add, so a second WLED follows right away; the new one comes on Apparaten by DevicesChanged.
// Zoeken lists the WLEDs on the network that are not added yet (IWledFinder), each with a Toevoegen
// of its own that saves its name or its IP address, as chosen.
public sealed partial class WledAddViewModel : ObservableObject
{
    private readonly EngineSession _session;
    private readonly IWledFinder _finder;

    private IReadOnlyList<FoundWled> _newWleds = [];
    private CancellationTokenSource? _search;

    internal WledAddViewModel(EngineSession session, IWledFinder? finder = null)
    {
        _session = session;
        _finder = finder ?? NoWledFinder.Instance;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string Address { get; set; } = string.Empty;

    // While the engine looks or the app searches; Toevoegen waits meanwhile.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddFoundCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    public bool HasMessage => Message is not null;

    // The message says why nothing was added, so it shows with a warning mark.
    [ObservableProperty]
    public partial bool IsProblem { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFound))]
    public partial IReadOnlyList<FoundWledItem> Found { get; private set; } = [];

    public bool HasFound => Found.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SavesIpAddress))]
    public partial bool SavesName { get; set; } = true;

    public bool SavesIpAddress
    {
        get => !SavesName;
        set => SavesName = !value;
    }

    public void CancelSearch() => _search?.Cancel();

    partial void OnSavesNameChanged(bool value) => ShowFound(_newWleds);

    private bool CanAdd() => !IsBusy && !string.IsNullOrWhiteSpace(Address);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        if (await AddAsync(Address.Trim()) == WledProbeOutcome.Added)
        {
            Address = string.Empty;
        }
    }

    private bool CanAddFound() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAddFound))]
    private Task AddFoundAsync(FoundWledItem? found) => found is null ? Task.CompletedTask : AddAsync(found.Address);

    // Stays enabled while it searches: a button that is disabled loses the keyboard focus.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Show(Strings.WledSearching, isProblem: false);
        using var search = new CancellationTokenSource();
        _search = search;
        try
        {
            var found = await _finder.FindAsync(search.Token);
            var added = _session.Api is { } engine ? await engine.GetWledDevicesAsync(search.Token) : [];
            ShowFound([.. found.Where(wled => !added.Any(wled.IsSameAs))]);
            Show(SearchResult(found.Count), isProblem: false);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
            Message = null;
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
            Show(Strings.WledSearchFailed, isProblem: true);
        }
        finally
        {
            _search = null;
            IsBusy = false;
        }
    }

    private string SearchResult(int foundCount) => foundCount switch
    {
        0 => Strings.WledSearchNone,
        _ when !HasFound => Strings.WledSearchNoneNew,
        _ => UiText.ForCount(Found.Count, Strings.WledSearchFoundOne, Strings.WledSearchFound, Found.Count),
    };

    private void ShowFound(IReadOnlyList<FoundWled> wleds)
    {
        _newWleds = wleds;
        Found = [.. wleds.Select(wled => FoundWledItem.For(wled, SavesName))];
    }

    // Null when the engine did not say what became of it.
    private async Task<WledProbeOutcome?> AddAsync(string address)
    {
        if (_session.Api is not { } engine)
        {
            Show(Strings.WledAddFailed, isProblem: true);
            return null;
        }

        IsBusy = true;
        Show(Strings.WledAddLooking, isProblem: false);
        try
        {
            var result = await engine.AddWledAsync(address);
            ShowResult(address, result);
            return result.Outcome;
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
            Show(Strings.WledAddFailed, isProblem: true);
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowResult(string address, WledProbeResult result)
    {
        var name = result.Name ?? address;
        switch (result.Outcome)
        {
            case WledProbeOutcome.Added:
                Show(UiText.Format(Strings.WledAdded, name, UiText.LedCount(result.LedCount)), isProblem: false);
                RemoveFound(address);
                break;
            case WledProbeOutcome.AlreadyAdded:
                Show(UiText.Format(Strings.WledAlreadyAdded, name), isProblem: false);
                RemoveFound(address);
                break;
            case WledProbeOutcome.InvalidAddress:
                Show(Strings.WledInvalidAddress, isProblem: true);
                break;
            case WledProbeOutcome.NotWled:
                Show(Strings.WledNotWled, isProblem: true);
                break;
            default:
                Show(IsNameWithKnownIpAddress(address) ? Strings.WledNameUnreachable : Strings.WledUnreachable, isProblem: true);
                break;
        }
    }

    private bool IsNameWithKnownIpAddress(string address) =>
        _newWleds.Any(wled => wled.IpAddress is not null && string.Equals(wled.Host, address, StringComparison.OrdinalIgnoreCase));

    private void RemoveFound(string address)
    {
        var added = new FoundWled(address, address, null);
        ShowFound([.. _newWleds.Where(wled => !wled.IsSameAs(added))]);
    }

    private void Show(string message, bool isProblem)
    {
        IsProblem = isProblem;
        Message = message;
    }
}
