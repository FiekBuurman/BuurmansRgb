using System.Diagnostics;
using BuurmansRgb.Contracts;
using BuurmansRgb.UI.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// The small window of "WLED toevoegen": an address and Toevoegen. The engine first asks the address
// for /json/info and only adds a WLED that answers (IEngineApi.AddWledAsync), so the message says
// what it found, "WLED-Bureau, 120 LED's", or why nothing was added. The window stays open after
// an add, so a second WLED follows right away; the new one comes on Apparaten by DevicesChanged.
public sealed partial class WledAddViewModel : ObservableObject
{
    private readonly EngineSession _session;

    internal WledAddViewModel(EngineSession session) => _session = session;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string Address { get; set; } = string.Empty;

    // While the engine looks; Toevoegen waits meanwhile.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    public bool HasMessage => Message is not null;

    // The message says why nothing was added, so it shows with a warning mark.
    [ObservableProperty]
    public partial bool IsProblem { get; private set; }

    private bool CanAdd() => !IsBusy && !string.IsNullOrWhiteSpace(Address);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        if (_session.Api is not { } engine)
        {
            Show(Strings.WledAddFailed, isProblem: true);
            return;
        }

        var address = Address.Trim();
        IsBusy = true;
        Show(Strings.WledAddLooking, isProblem: false);
        try
        {
            ShowResult(address, await engine.AddWledAsync(address));
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
            Show(Strings.WledAddFailed, isProblem: true);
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
                Address = string.Empty;
                break;
            case WledProbeOutcome.AlreadyAdded:
                Show(UiText.Format(Strings.WledAlreadyAdded, name), isProblem: false);
                break;
            case WledProbeOutcome.InvalidAddress:
                Show(Strings.WledInvalidAddress, isProblem: true);
                break;
            case WledProbeOutcome.NotWled:
                Show(Strings.WledNotWled, isProblem: true);
                break;
            default:
                Show(Strings.WledUnreachable, isProblem: true);
                break;
        }
    }

    private void Show(string message, bool isProblem)
    {
        IsProblem = isProblem;
        Message = message;
    }
}
