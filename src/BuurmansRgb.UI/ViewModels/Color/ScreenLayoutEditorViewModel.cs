using BuurmansRgb.Core;
using BuurmansRgb.UI.Resources;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BuurmansRgb.UI.ViewModels;

// Where the LEDs of a WLED sit around the monitor. Every change goes on at once (LayoutChanged);
// the call queue lets a newer one replace the one that waits.
public sealed partial class ScreenLayoutEditorViewModel : ObservableObject
{
    public const int QuickSmoothing = 80;
    public const int NormalSmoothing = ScreenLayout.DefaultSmoothing;
    public const int CalmSmoothing = 300;

    // As a double, as a slider takes them.
    public const double MinDepth = ScreenLayout.MinDepth;
    public const double MaxDepth = ScreenLayout.MaxDepth;
    public const double MaxColorStrength = ScreenLayout.MaxColorStrength;

    private int _ledCount;

    internal ScreenLayoutEditorViewModel()
    {
        Top = new(Strings.ScreenSideTop, count => ChangeLeds(leds => leds with { Top = count }));
        Right = new(Strings.ScreenSideRight, count => ChangeLeds(leds => leds with { Right = count }));
        Bottom = new(Strings.ScreenSideBottom, count => ChangeLeds(leds => leds with { Bottom = count }));
        Left = new(Strings.ScreenSideLeft, count => ChangeLeds(leds => leds with { Left = count }));
        BottomGap = new(Strings.ScreenBottomGap, count => Change(Layout with { BottomGap = count }), Strings.ScreenBottomGapHelp);
        Steppers = [Top, Right, Bottom, Left, BottomGap];
        Refresh();
    }

    public event EventHandler<ScreenLayout>? LayoutChanged;

    public event EventHandler? FirstLedRequested;

    public LedCountStepperViewModel Top { get; }

    public LedCountStepperViewModel Right { get; }

    public LedCountStepperViewModel Bottom { get; }

    public LedCountStepperViewModel Left { get; }

    public LedCountStepperViewModel BottomGap { get; }

    public IReadOnlyList<LedCountStepperViewModel> Steppers { get; }

    [ObservableProperty]
    public partial IReadOnlyList<ScreenLedPlace> Places { get; private set; } = [];

    [ObservableProperty]
    public partial string AssignmentText { get; private set; } = string.Empty;

    // Not during a pause, as the engine shows no first LED then.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowFirstLedCommand))]
    public partial bool CanShowFirstLed { get; internal set; } = true;

    public bool StartsBottomLeft
    {
        get => Layout.StartCorner == ScreenCorner.BottomLeft;
        set => StartAt(value, ScreenCorner.BottomLeft);
    }

    public bool StartsTopLeft
    {
        get => Layout.StartCorner == ScreenCorner.TopLeft;
        set => StartAt(value, ScreenCorner.TopLeft);
    }

    public bool StartsTopRight
    {
        get => Layout.StartCorner == ScreenCorner.TopRight;
        set => StartAt(value, ScreenCorner.TopRight);
    }

    public bool StartsBottomRight
    {
        get => Layout.StartCorner == ScreenCorner.BottomRight;
        set => StartAt(value, ScreenCorner.BottomRight);
    }

    public bool IsClockwise
    {
        get => Layout.IsClockwise;
        set => ChangeWhenChosen(value, Layout with { IsClockwise = true });
    }

    public bool IsCounterclockwise
    {
        get => !Layout.IsClockwise;
        set => ChangeWhenChosen(value, Layout with { IsClockwise = false });
    }

    // Three choices; another time from settings.json is none of them and stays until one is chosen.
    public bool IsQuick
    {
        get => Layout.Smoothing == QuickSmoothing;
        set => ChangeWhenChosen(value, Layout with { Smoothing = QuickSmoothing });
    }

    public bool IsNormal
    {
        get => Layout.Smoothing == NormalSmoothing;
        set => ChangeWhenChosen(value, Layout with { Smoothing = NormalSmoothing });
    }

    public bool IsCalm
    {
        get => Layout.Smoothing == CalmSmoothing;
        set => ChangeWhenChosen(value, Layout with { Smoothing = CalmSmoothing });
    }

    public double Depth
    {
        get => Layout.Depth;
        set => Change(Layout with { Depth = (int)Math.Clamp(Math.Round(value), MinDepth, MaxDepth) });
    }

    public double ColorStrength
    {
        get => Layout.ColorStrength;
        set => Change(Layout with { ColorStrength = (int)Math.Clamp(Math.Round(value), 0, MaxColorStrength) });
    }

    internal ScreenLayout Layout { get; private set; } = ScreenLayout.Default;

    private ScreenLedCounts Leds => Layout.Leds ?? ScreenLedCounts.Spread(_ledCount);

    internal void Show(ScreenLayout layout, int ledCount)
    {
        Layout = layout;
        _ledCount = ledCount;
        Refresh();
    }

    internal void ShowLedCount(int ledCount) => Show(Layout, ledCount);

    internal void Change(ScreenLayout layout)
    {
        if (layout == Layout)
        {
            return;
        }

        Layout = layout;
        Refresh();
        LayoutChanged?.Invoke(this, layout);
    }

    [RelayCommand(CanExecute = nameof(CanShowFirstLed))]
    private void ShowFirstLed() => FirstLedRequested?.Invoke(this, EventArgs.Empty);

    private void ChangeLeds(Func<ScreenLedCounts, ScreenLedCounts> change) => Change(Layout with { Leds = change(Leds) });

    private void StartAt(bool isChosen, ScreenCorner corner) => ChangeWhenChosen(isChosen, Layout with { StartCorner = corner });

    // A radio button that is switched off by another one of its group changes nothing.
    private void ChangeWhenChosen(bool isChosen, ScreenLayout layout)
    {
        if (isChosen)
        {
            Change(layout);
        }
    }

    private void Refresh()
    {
        var leds = Leds;
        Top.Show(leds.Top);
        Right.Show(leds.Right);
        Bottom.Show(leds.Bottom);
        Left.Show(leds.Left);
        BottomGap.Show(Layout.BottomGap);
        Places = Layout.PlaceLeds(_ledCount);
        AssignmentText = AssignmentTextOf(Places.Count);
        OnPropertyChanged(nameof(StartsBottomLeft));
        OnPropertyChanged(nameof(StartsTopLeft));
        OnPropertyChanged(nameof(StartsTopRight));
        OnPropertyChanged(nameof(StartsBottomRight));
        OnPropertyChanged(nameof(IsClockwise));
        OnPropertyChanged(nameof(IsCounterclockwise));
        OnPropertyChanged(nameof(IsQuick));
        OnPropertyChanged(nameof(IsNormal));
        OnPropertyChanged(nameof(IsCalm));
        OnPropertyChanged(nameof(Depth));
        OnPropertyChanged(nameof(ColorStrength));
    }

    private string AssignmentTextOf(int assigned)
    {
        var missing = _ledCount - assigned;
        return missing switch
        {
            0 => UiText.ForCount(_ledCount, Strings.ScreenLedsAllAssignedOne, Strings.ScreenLedsAllAssigned, _ledCount),
            > 0 => UiText.ForCount(missing, Strings.ScreenLedsMissingOne, Strings.ScreenLedsMissing, missing),
            _ => UiText.ForCount(-missing, Strings.ScreenLedsSurplusOne, Strings.ScreenLedsSurplus, -missing, _ledCount),
        };
    }
}
