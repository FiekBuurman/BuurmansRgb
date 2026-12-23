using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// A number of LEDs with − and + beside it, such as those above the monitor. Both stay enabled at the
// ends, so the keyboard focus never falls away.
public sealed partial class LedCountStepperViewModel : ObservableObject
{
    private readonly Action<int> _change;

    internal LedCountStepperViewModel(string label, Action<int> change, string? helpText = null)
    {
        _change = change;
        Label = label;
        HelpText = helpText;
        DecreaseAccessibleName = UiText.Format(Strings.ScreenLedsDecreaseAccessibleName, label);
        IncreaseAccessibleName = UiText.Format(Strings.ScreenLedsIncreaseAccessibleName, label);
    }

    public string Label { get; }

    public string? HelpText { get; }

    public string DecreaseAccessibleName { get; }

    public string IncreaseAccessibleName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountAccessibleName))]
    public partial int Count { get; private set; }

    public string CountAccessibleName => UiText.Format(Strings.ScreenLedsAccessibleName, Label, UiText.LedCount(Count));

    internal void Show(int count) => Count = count;

    [RelayCommand]
    private void Decrease() => Step(-1);

    [RelayCommand]
    private void Increase() => Step(1);

    private void Step(int by)
    {
        var count = Math.Clamp(Count + by, 0, ScreenLedCounts.MaximumPerSide);
        if (count != Count)
        {
            _change(count);
        }
    }
}
