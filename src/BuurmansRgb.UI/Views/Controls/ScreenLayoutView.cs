using System.Windows;
using System.Windows.Media;
using BuurmansRgb.Core;

namespace BuurmansRgb.UI.Views;

// The monitor as an empty rectangle with the LEDs of a WLED around it in the colors they have now,
// never with what is on the screen. LED 1 has a ring; a place without an LED is an open circle.
// Drawn by one element, as SmallLedStrip. Only decoration: the text and the controls beside it tell
// a screen reader the same.
public sealed class ScreenLayoutView : FrameworkElement
{
    internal const double MaxDiameter = 10.0;
    internal const double MinDiameter = 2.0;

    private const double MaxWidthOfView = 480.0;
    private const double MonitorRatio = 9.0 / 16.0;
    private const double LedShareOfPlace = 0.8;

    // From the edge of the monitor to the middle of the LEDs, and from there to the edge of the view.
    private const double Band = 12.0;
    private const double RingGap = 2.5;
    private const double CornerRadius = 4.0;

    public static readonly DependencyProperty PlacesProperty = DependencyProperty.Register(
        nameof(Places), typeof(IReadOnlyList<ScreenLedPlace>), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ColorsProperty = DependencyProperty.Register(
        nameof(Colors), typeof(IReadOnlyList<RgbColor>), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MonitorBrushProperty = DependencyProperty.Register(
        nameof(MonitorBrush), typeof(Brush), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        nameof(LineBrush), typeof(Brush), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FirstLedBrushProperty = DependencyProperty.Register(
        nameof(FirstLedBrush), typeof(Brush), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OffBrushProperty = DependencyProperty.Register(
        nameof(OffBrush), typeof(Brush), typeof(ScreenLayoutView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ScreenLedPlace>? Places
    {
        get => (IReadOnlyList<ScreenLedPlace>?)GetValue(PlacesProperty);
        set => SetValue(PlacesProperty, value);
    }

    public IReadOnlyList<RgbColor>? Colors
    {
        get => (IReadOnlyList<RgbColor>?)GetValue(ColorsProperty);
        set => SetValue(ColorsProperty, value);
    }

    public Brush? MonitorBrush
    {
        get => (Brush?)GetValue(MonitorBrushProperty);
        set => SetValue(MonitorBrushProperty, value);
    }

    public Brush? LineBrush
    {
        get => (Brush?)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public Brush? FirstLedBrush
    {
        get => (Brush?)GetValue(FirstLedBrushProperty);
        set => SetValue(FirstLedBrushProperty, value);
    }

    public Brush? OffBrush
    {
        get => (Brush?)GetValue(OffBrushProperty);
        set => SetValue(OffBrushProperty, value);
    }

    // The middle of an LED on the line around the monitor, going clockwise.
    internal static Point CenterOf(ScreenLedPlace place, Rect line)
    {
        var along = (place.From + place.To) / 2.0;
        return place.Side switch
        {
            ScreenSide.Top => new(line.Left + along * line.Width, line.Top),
            ScreenSide.Right => new(line.Right, line.Top + along * line.Height),
            ScreenSide.Bottom => new(line.Right - along * line.Width, line.Bottom),
            _ => new(line.Left, line.Bottom - along * line.Height),
        };
    }

    // One size for every LED, so that also those on the fullest side stay apart.
    internal static double DiameterOf(IReadOnlyList<ScreenLedPlace> places, Rect line)
    {
        var room = MaxDiameter / LedShareOfPlace;
        foreach (var place in places)
        {
            var side = place.Side is ScreenSide.Top or ScreenSide.Bottom ? line.Width : line.Height;
            room = Math.Min(room, (place.To - place.From) * side);
        }

        return Math.Max(room * LedShareOfPlace, MinDiameter);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = Math.Min(availableSize.Width, MaxWidthOfView);
        return new(width, HeightOf(width));
    }

    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Places is not { } places || ActualWidth <= 4 * Band || ActualHeight <= 4 * Band)
        {
            return;
        }

        var line = new Rect(Band, Band, ActualWidth - 2 * Band, ActualHeight - 2 * Band);
        var monitor = Rect.Inflate(line, -Band, -Band);
        var linePen = LedRing.PenOf(LineBrush);
        drawingContext.DrawRoundedRectangle(MonitorBrush, linePen, monitor, CornerRadius, CornerRadius);

        var radius = DiameterOf(places, line) / 2.0;
        var ledCount = Colors?.Count ?? 0;
        for (var led = 0; led < places.Count; led++)
        {
            var center = CenterOf(places[led], line);
            if (led >= ledCount)
            {
                drawingContext.DrawEllipse(null, linePen, center, radius, radius);
                continue;
            }

            var color = Colors![led];
            if (LedRing.IsDark(color))
            {
                drawingContext.DrawEllipse(OffBrush, linePen, center, radius, radius);
            }
            else
            {
                drawingContext.DrawEllipse(ColorBrushes.Get(color), null, center, radius, radius);
            }
        }

        if (places.Count > 0)
        {
            var ringRadius = radius + RingGap;
            drawingContext.DrawEllipse(null, LedRing.PenOf(FirstLedBrush), CenterOf(places[0], line), ringRadius, ringRadius);
        }
    }

    private static double HeightOf(double width) => Math.Max((width - 4 * Band) * MonitorRatio, 0.0) + 4 * Band;
}
