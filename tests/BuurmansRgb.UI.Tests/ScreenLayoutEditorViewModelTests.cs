using BuurmansRgb.Core;
using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Tests;

// The editor of the place of the LEDs, on its own. The texts are spelled out, so a change to them is
// a choice.
public sealed class ScreenLayoutEditorViewModelTests
{
    private readonly ScreenLayoutEditorViewModel _editor = new();
    private readonly List<ScreenLayout> _changes = [];

    public ScreenLayoutEditorViewModelTests() => _editor.LayoutChanged += (_, layout) => _changes.Add(layout);

    [Fact]
    public void Show_WhenTheLayoutHasNoCounts_ShowsTheLedsSpreadAroundTheMonitor()
    {
        _editor.Show(ScreenLayout.Default, 100);

        Assert.Equal(ScreenLedCounts.Spread(100), CountsOfTheSteppers());
        Assert.Equal(100, _editor.Places.Count);
        Assert.Equal("Alle 100 LED's zijn ingedeeld.", _editor.AssignmentText);
        Assert.Empty(_changes);
    }

    [Theory]
    [InlineData(100, "Alle 100 LED's zijn ingedeeld.")]
    [InlineData(101, "Nog 1 LED niet ingedeeld.")]
    [InlineData(106, "Nog 6 LED's niet ingedeeld.")]
    [InlineData(99, "1 LED te veel ingedeeld. De strip heeft er 99.")]
    [InlineData(94, "6 LED's te veel ingedeeld. De strip heeft er 94.")]
    public void AssignmentText_WhenTheCountsDoOrDoNotFit_SaysSo(int ledCount, string expected)
    {
        _editor.Show(ScreenLayout.Default with { Leds = new(30, 20, 30, 20) }, ledCount);

        Assert.Equal(expected, _editor.AssignmentText);
    }

    [Fact]
    public void Increase_WhenTheLayoutHasNoCounts_KeepsTheOtherSides()
    {
        _editor.Show(ScreenLayout.Default, 100);
        var spread = ScreenLedCounts.Spread(100);

        _editor.Top.IncreaseCommand.Execute(null);

        Assert.Equal(ScreenLayout.Default with { Leds = spread with { Top = spread.Top + 1 } }, Assert.Single(_changes));
        Assert.Equal(spread.Top + 1, _editor.Top.Count);
        Assert.Equal("1 LED te veel ingedeeld. De strip heeft er 100.", _editor.AssignmentText);
    }

    [Fact]
    public void Steppers_WhenPressed_ChangeTheirOwnPart()
    {
        _editor.Show(ScreenLayout.Default with { Leds = new(10, 20, 30, 40), BottomGap = 5 }, 100);

        foreach (var stepper in _editor.Steppers)
        {
            stepper.DecreaseCommand.Execute(null);
        }

        Assert.Equal(ScreenLayout.Default with { Leds = new(9, 19, 29, 39), BottomGap = 4 }, _changes[^1]);
        Assert.Equal(["Boven", "Rechts", "Onder", "Links", "Gat onderaan"], _editor.Steppers.Select(stepper => stepper.Label));
    }

    [Fact]
    public void Steppers_WhenAtTheirEnd_ChangeNothing()
    {
        _editor.Show(ScreenLayout.Default with { Leds = new(0, ScreenLedCounts.MaximumPerSide, 0, 0) }, 100);

        _editor.Top.DecreaseCommand.Execute(null);
        _editor.Right.IncreaseCommand.Execute(null);
        _editor.BottomGap.DecreaseCommand.Execute(null);

        Assert.Empty(_changes);
    }

    [Theory]
    [InlineData(nameof(ScreenLayoutEditorViewModel.StartsBottomLeft), ScreenCorner.BottomLeft)]
    [InlineData(nameof(ScreenLayoutEditorViewModel.StartsTopLeft), ScreenCorner.TopLeft)]
    [InlineData(nameof(ScreenLayoutEditorViewModel.StartsTopRight), ScreenCorner.TopRight)]
    [InlineData(nameof(ScreenLayoutEditorViewModel.StartsBottomRight), ScreenCorner.BottomRight)]
    public void StartCorner_WhenChosen_IsTheOnlyOneChosen(string property, ScreenCorner corner)
    {
        var other = corner == ScreenCorner.BottomLeft ? ScreenCorner.TopRight : ScreenCorner.BottomLeft;
        _editor.Show(ScreenLayout.Default with { StartCorner = other }, 100);

        typeof(ScreenLayoutEditorViewModel).GetProperty(property)!.SetValue(_editor, true);

        Assert.Equal(corner, Assert.Single(_changes).StartCorner);
        Assert.Single([_editor.StartsBottomLeft, _editor.StartsTopLeft, _editor.StartsTopRight, _editor.StartsBottomRight], isChosen => isChosen);
    }

    [Fact]
    public void Direction_WhenChosen_TurnsTheLedsAround()
    {
        _editor.Show(ScreenLayout.Default, 100);

        _editor.IsCounterclockwise = true;

        Assert.False(Assert.Single(_changes).IsClockwise);
        Assert.False(_editor.IsClockwise);
        Assert.Equal(ScreenSide.Bottom, _editor.Places[0].Side);
    }

    [Theory]
    [InlineData(nameof(ScreenLayoutEditorViewModel.IsQuick), 80)]
    [InlineData(nameof(ScreenLayoutEditorViewModel.IsNormal), 150)]
    [InlineData(nameof(ScreenLayoutEditorViewModel.IsCalm), 300)]
    public void Smoothing_WhenChosen_TakesItsTime(string property, int milliseconds)
    {
        _editor.Show(ScreenLayout.Default with { Smoothing = 400 }, 100);
        Assert.DoesNotContain(true, new[] { _editor.IsQuick, _editor.IsNormal, _editor.IsCalm });

        typeof(ScreenLayoutEditorViewModel).GetProperty(property)!.SetValue(_editor, true);

        Assert.Equal(milliseconds, Assert.Single(_changes).Smoothing);
    }

    // WPF writes false to the buttons that the chosen one switches off.
    [Fact]
    public void Choices_WhenSwitchedOffByAnother_ChangeNothing()
    {
        _editor.Show(ScreenLayout.Default, 100);

        _editor.StartsBottomLeft = false;
        _editor.IsClockwise = false;
        _editor.IsNormal = false;

        Assert.Empty(_changes);
        Assert.True(_editor.StartsBottomLeft);
    }

    [Theory]
    [InlineData(24.6, 25)]
    [InlineData(0, 1)]
    [InlineData(80, 50)]
    public void Depth_WhenSet_IsAWholePercentageWithinTheLimits(double value, int expected)
    {
        _editor.Show(ScreenLayout.Default, 100);

        _editor.Depth = value;

        Assert.Equal(expected, Assert.Single(_changes).Depth);
    }

    [Theory]
    [InlineData(24.6, 25)]
    [InlineData(-3, 0)]
    [InlineData(120, 100)]
    public void ColorStrength_WhenSet_IsAWholePercentageWithinTheLimits(double value, int expected)
    {
        _editor.Show(ScreenLayout.Default, 100);

        _editor.ColorStrength = value;

        Assert.Equal(expected, Assert.Single(_changes).ColorStrength);
    }

    // Another strip in WLED, or another number set there: the choices of the user stay.
    [Fact]
    public void ShowLedCount_WhenTheCountsAreSet_KeepsThemAndSaysWhatIsLeft()
    {
        var layout = ScreenLayout.Default with { Leds = new(30, 20, 30, 20) };
        _editor.Show(layout, 100);

        _editor.ShowLedCount(110);

        Assert.Equal(layout, _editor.Layout);
        Assert.Equal("Nog 10 LED's niet ingedeeld.", _editor.AssignmentText);
        Assert.Empty(_changes);
    }

    [Fact]
    public void ShowLedCount_WhenNoCountsAreSet_SpreadsTheNewCount()
    {
        _editor.Show(ScreenLayout.Default, 100);

        _editor.ShowLedCount(60);

        Assert.Equal(ScreenLedCounts.Spread(60), CountsOfTheSteppers());
        Assert.Equal("Alle 60 LED's zijn ingedeeld.", _editor.AssignmentText);
        Assert.Empty(_changes);
    }

    private ScreenLedCounts CountsOfTheSteppers() => new(_editor.Top.Count, _editor.Right.Count, _editor.Bottom.Count, _editor.Left.Count);
}
